using KerzelPay.Data;
using KerzelPay.Helpers;
using KerzelPay.Models;
using Microsoft.EntityFrameworkCore;

namespace KerzelPay.Services
{
    public class AgentCashService
    {
        /// <summary>The most an agent can deposit at once, in dollars.</summary>
        private const decimal MaxCashInUsd = 100_000m;

        private readonly ApplicationDbContext _db;
        private readonly ILogger<AgentCashService> _logger;

        public AgentCashService(ApplicationDbContext db, ILogger<AgentCashService> logger)
        {
            _db = db;
            _logger = logger;
        }

        /// <summary>
        /// Cash-in: customer hands cash to the agent, agent credits their account.
        /// </summary>
        public async Task<AgentCashResult> CashInAsync(
            int agentId,
            string customerAccountSerial,
            decimal amount,
            string? note,
            Guid? formId = null)
        {
            var alreadyDone = await FindDoneAsync(formId, agentId);
            if (alreadyDone != null) return alreadyDone;

            using var tx = await _db.Database.BeginTransactionAsync();

            try
            {
                var agent = await _db.Agents
                    .Include(a => a.User)
                    .FirstOrDefaultAsync(a => a.Id == agentId);

                if (agent == null || agent.Status != AgentStatus.Approved)
                    return AgentCashResult.Fail("Agent not authorized.");

                var account = await _db.Accounts
                    .Include(a => a.Currency)
                    .Include(a => a.User)
                    .FirstOrDefaultAsync(a => a.SerialNumber == customerAccountSerial);

                if (account == null)
                    return AgentCashResult.Fail("Customer account not found.");

                if (amount <= 0)
                    return AgentCashResult.Fail("Amount must be positive.");

                var limit = MaxCashInUsd * account.Currency.ExchangeRateToUsd;
                if (amount > limit)
                    return AgentCashResult.Fail($"You can deposit up to {account.Currency.Symbol}{limit:N2} at a time.");

                var commissionRate = await GetAgentCommissionRateAsync();
                var commission = Math.Round(amount * commissionRate, 2);

                // Record the transaction
                var transfer = new Transfer
                {
                    TrackingNumber = SerialNumberGenerator.GenerateTransferTrackingNumber(),
                    Type = TransferType.TopUp,                       // Cash-in is essentially a top-up
                    Status = TransferStatus.Completed,
                    DestinationAccountId = account.Id,
                    Amount = amount,
                    ConvertedAmount = amount,
                    ExchangeRate = 1m,
                    Commission = commission,
                    SourceCurrencyCode = account.Currency.Code,
                    DestinationCurrencyCode = account.Currency.Code,
                    AgentId = agent.Id,
                    Note = note,
                    FormId = formId,
                    CreatedAt = DateTime.UtcNow,
                    CompletedAt = DateTime.UtcNow
                };

                _db.Transfers.Add(transfer);

                // Notify the customer
                _db.Notifications.Add(new Notification
                {
                    UserId = account.UserId,
                    Title = "Cash deposit received",
                    Message = $"You deposited {account.Currency.Symbol}{amount:N2} via agent " +
                              $"{agent.StoreName}. Tracking: {transfer.TrackingNumber}"
                });

                // Save the record first: a second press of the button stops here, because FormId is unique
                await _db.SaveChangesAsync();
                await _db.AddMoneyAsync(account.Id, amount);
                await AddCommissionAsync(agent.Id, commission, account.Currency.Code);
                await tx.CommitAsync();

                return AgentCashResult.Ok(transfer, commission);
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                _db.ChangeTracker.Clear();
                alreadyDone = await FindDoneAsync(formId, agentId);
                if (alreadyDone != null) return alreadyDone;

                _logger.LogError(ex, "Cash-in failed");
                return AgentCashResult.Fail("Something went wrong and nothing was deposited. Please try again.");
            }
        }

        /// <summary>
        /// Cash-out: recipient picks up an OMT transfer in cash from an agent.
        /// </summary>
        public async Task<AgentCashResult> CashOutAsync(
            int agentId,
            string trackingNumber,
            string recipientIdProof)
        {
            using var tx = await _db.Database.BeginTransactionAsync();

            try
            {
                var agent = await _db.Agents.FirstOrDefaultAsync(a => a.Id == agentId);
                if (agent == null || agent.Status != AgentStatus.Approved)
                    return AgentCashResult.Fail("Agent not authorized.");

                var transfer = await _db.Transfers
                    .Include(t => t.SourceAccount)
                    .FirstOrDefaultAsync(t => t.TrackingNumber == trackingNumber);

                if (transfer == null)
                    return AgentCashResult.Fail("Transfer not found. Check the tracking number.");

                if (transfer.Type != TransferType.MobileOmt)
                    return AgentCashResult.Fail("Only OMT mobile transfers can be cashed out.");

                if (transfer.Status != TransferStatus.Pending)
                    return AgentCashResult.Fail($"Transfer is already {transfer.Status}. Cannot cash out.");

                // Calculate agent's commission cut
                var commissionRate = await GetAgentCommissionRateAsync();
                var commission = Math.Round(transfer.Amount * commissionRate, 2);

                // Mark the transfer complete, but only if it's still pending.
                // When two agents confirm at the same moment, the second one stops here.
                var completed = await _db.Transfers
                    .Where(t => t.Id == transfer.Id && t.Status == TransferStatus.Pending)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(t => t.Status, TransferStatus.Completed)
                        .SetProperty(t => t.CompletedAt, DateTime.UtcNow)
                        .SetProperty(t => t.AgentId, agent.Id)
                        .SetProperty(t => t.RecipientIdProof, recipientIdProof));
                if (completed == 0)
                    return AgentCashResult.Fail("This transfer was just collected. Do not hand over cash.");

                // Credit the agent's commission
                await AddCommissionAsync(agent.Id, commission, transfer.SourceCurrencyCode);

                // Notify the sender (the cash-out happened)
                if (transfer.SourceAccount != null)
                {
                    _db.Notifications.Add(new Notification
                    {
                        UserId = transfer.SourceAccount.UserId,
                        Title = "Your OMT transfer was collected",
                        Message = $"{transfer.RecipientName} picked up " +
                                  $"{transfer.SourceCurrencyCode} {transfer.Amount:N2} at " +
                                  $"{agent.StoreName}. Tracking: {transfer.TrackingNumber}"
                    });
                }

                await _db.SaveChangesAsync();
                await tx.CommitAsync();

                return AgentCashResult.Ok(transfer, commission);
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                _logger.LogError(ex, "Cash-out failed");
                return AgentCashResult.Fail("Something went wrong and the pickup isn't confirmed. Do not hand over cash. Please try again.");
            }
        }

        /// <summary>
        /// The deposit that was already made with this form, if the agent pressed the button more than once.
        /// </summary>
        private async Task<AgentCashResult?> FindDoneAsync(Guid? formId, int agentId)
        {
            if (formId == null) return null;

            var done = await _db.Transfers.FirstOrDefaultAsync(t => t.FormId == formId && t.AgentId == agentId);
            return done == null
                ? null
                : new AgentCashResult { Success = true, Transfer = done, Commission = done.Commission, AlreadyDone = true };
        }

        private async Task AddCommissionAsync(int agentId, decimal commission, string currencyCode)
        {
            var earned = await ToUsdAsync(commission, currencyCode);
            await _db.Agents
                .Where(a => a.Id == agentId)
                .ExecuteUpdateAsync(s => s.SetProperty(a => a.TotalCommission, a => a.TotalCommission + earned));
        }

        // Agents' earnings are kept in dollars, whatever currency the customer used
        private async Task<decimal> ToUsdAsync(decimal amount, string currencyCode)
        {
            var rate = await _db.Currencies
                .Where(c => c.Code == currencyCode)
                .Select(c => c.ExchangeRateToUsd)
                .FirstAsync();
            return Math.Round(amount / rate, 2);
        }

        public async Task<decimal> GetAgentCommissionRateAsync()
        {
            var setting = await _db.AppSettings
                .FirstOrDefaultAsync(s => s.Key == "AgentCommissionPercent");

            if (setting != null && decimal.TryParse(setting.Value, out var rate))
            {
                return rate / 100m;   // stored as "0.5" meaning 0.5%, return 0.005
            }
            return 0.005m;            // fallback: 0.5%
        }
    }

    public class AgentCashResult
    {
        public bool Success { get; set; }
        public string? ErrorMessage { get; set; }
        public Transfer? Transfer { get; set; }
        public decimal Commission { get; set; }

        /// <summary>The same form was sent before, so this is the deposit it made then.</summary>
        public bool AlreadyDone { get; set; }

        public static AgentCashResult Ok(Transfer t, decimal commission) =>
            new() { Success = true, Transfer = t, Commission = commission };

        public static AgentCashResult Fail(string error) =>
            new() { Success = false, ErrorMessage = error };
    }
}