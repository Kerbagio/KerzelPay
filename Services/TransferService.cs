using KerzelPay.Data;
using KerzelPay.Helpers;
using KerzelPay.Models;
using Microsoft.EntityFrameworkCore;

namespace KerzelPay.Services
{
    public class TransferService
    {
        /// <summary>The most that can be sent at once, in dollars.</summary>
        private const decimal MaxTransferUsd = 1_000_000m;

        private readonly ApplicationDbContext _db;
        private readonly CurrencyService _currencyService;
        private readonly IEmailService _emailService;
        private readonly ILogger<TransferService> _logger;

        private async Task<decimal> GetCommissionRateAsync()
        {
            var setting = await _db.AppSettings
                .FirstOrDefaultAsync(s => s.Key == "CommissionPercent");

            if (setting != null && decimal.TryParse(setting.Value, out var rate))
            {
                return rate / 100m;  // stored as "1.5" meaning 1.5%, return 0.015
            }
            return 0.01m;   // fallback: 1%
        }

        public TransferService(
            ApplicationDbContext db,
            CurrencyService currencyService,
            IEmailService emailService,
            ILogger<TransferService> logger)
        {
            _db = db;
            _currencyService = currencyService;
            _emailService = emailService;
            _logger = logger;
        }

        /// <summary>
        /// Account-to-account transfer between two Kerzel Pay accounts.
        /// </summary>
        public async Task<TransferResult> SendToAccountAsync(
            int sourceAccountId,
            string destinationSerial,
            decimal amount,
            string userId,
            string? note,
            Guid? formId = null)
        {
            var alreadySent = await FindSentAsync(formId, userId);
            if (alreadySent != null) return alreadySent;

            // Begin a DB transaction — either everything succeeds or NOTHING does
            using var dbTransaction = await _db.Database.BeginTransactionAsync();

            try
            {
                // Load source account (must belong to current user)
                var sourceAccount = await _db.Accounts
                    .Include(a => a.Currency)
                    .FirstOrDefaultAsync(a => a.Id == sourceAccountId && a.UserId == userId);

                if (sourceAccount == null)
                    return TransferResult.Fail("Source account not found.");

                // Load destination
                destinationSerial = destinationSerial.Trim().ToUpperInvariant();
                var destinationAccount = await _db.Accounts
                    .Include(a => a.Currency)
                    .FirstOrDefaultAsync(a => a.SerialNumber == destinationSerial);

                if (destinationAccount == null)
                    return TransferResult.Fail("Destination account does not exist.");

                if (destinationAccount.Id == sourceAccount.Id)
                    return TransferResult.Fail("You cannot transfer money to the same account.");

                var overLimit = CheckLimit(sourceAccount, amount);
                if (overLimit != null) return overLimit;

                // Calculate commission
                var commissionRate = await GetCommissionRateAsync();
                var commission = Math.Round(amount * commissionRate, 2);
                var totalDebit = amount + commission;

                // Check balance
                if (sourceAccount.Balance < totalDebit)
                    return await InsufficientFundsAsync(sourceAccount, totalDebit, commissionRate);

                // Convert if currencies differ
                var conversion = await _currencyService.ConvertAsync(
                    amount,
                    sourceAccount.Currency.Code,
                    destinationAccount.Currency.Code);

                if (conversion.ConvertedAmount <= 0)
                    return TransferResult.Fail(
                        $"This amount is less than {destinationAccount.Currency.Symbol}0.01, so nothing would arrive. Send more.");

                // Record the transfer
                var transfer = new Transfer
                {
                    TrackingNumber = SerialNumberGenerator.GenerateTransferTrackingNumber(),
                    Type = TransferType.AccountToAccount,
                    Status = TransferStatus.Completed,
                    SourceAccountId = sourceAccount.Id,
                    DestinationAccountId = destinationAccount.Id,
                    Amount = amount,
                    ConvertedAmount = conversion.ConvertedAmount,
                    ExchangeRate = conversion.ExchangeRate,
                    Commission = commission,
                    SourceCurrencyCode = sourceAccount.Currency.Code,
                    DestinationCurrencyCode = destinationAccount.Currency.Code,
                    Note = note,
                    FormId = formId,
                    CreatedAt = DateTime.UtcNow,
                    CompletedAt = DateTime.UtcNow
                };

                _db.Transfers.Add(transfer);

                // Notifications for both parties
                _db.Notifications.Add(new Notification
                {
                    UserId = userId,
                    Title = "Transfer sent",
                    Message = $"You sent {sourceAccount.Currency.Symbol}{amount:N2} " +
                              $"to {destinationAccount.SerialNumber}. " +
                              $"Tracking: {transfer.TrackingNumber}"
                });

                _db.Notifications.Add(new Notification
                {
                    UserId = destinationAccount.UserId,
                    Title = "Money received",
                    Message = $"You received {destinationAccount.Currency.Symbol}" +
                              $"{conversion.ConvertedAmount:N2} from {sourceAccount.SerialNumber}. " +
                              $"Tracking: {transfer.TrackingNumber}"
                });

                // Save the record first: a second press of the button stops here, because FormId is unique
                await _db.SaveChangesAsync();

                // Always change the account with the lower id first, so two transfers in opposite directions can't block each other
                if (sourceAccount.Id < destinationAccount.Id)
                {
                    if (!await _db.TryTakeMoneyAsync(sourceAccount.Id, totalDebit))
                        return await InsufficientFundsAsync(sourceAccount, totalDebit, commissionRate);
                    await _db.AddMoneyAsync(destinationAccount.Id, conversion.ConvertedAmount);
                }
                else
                {
                    await _db.AddMoneyAsync(destinationAccount.Id, conversion.ConvertedAmount);
                    if (!await _db.TryTakeMoneyAsync(sourceAccount.Id, totalDebit))
                        return await InsufficientFundsAsync(sourceAccount, totalDebit, commissionRate);
                }

                await dbTransaction.CommitAsync();

                // Emails go out after the commit, so we never send one for a rolled-back transfer
                await SendA2AEmailsAsync(transfer, sourceAccount, destinationAccount);

                return TransferResult.Ok(transfer);
            }
            catch (Exception ex)
            {
                await dbTransaction.RollbackAsync();  // something failed, undo everything
                return await FindSentOrFailAsync(ex, formId, userId);
            }
        }

        /// <summary>
        /// OMT-style transfer to a mobile number (recipient doesn't need a Kerzel Pay account).
        /// Money is debited from sender's account and held by the system until claimed by agent.
        /// For the demo, we simply mark it as Completed.
        /// </summary>
        public async Task<TransferResult> SendToMobileAsync(
            int sourceAccountId,
            string recipientMobile,
            string recipientName,
            decimal amount,
            string userId,
            string? note,
            Guid? formId = null)
        {
            var alreadySent = await FindSentAsync(formId, userId);
            if (alreadySent != null) return alreadySent;

            using var dbTransaction = await _db.Database.BeginTransactionAsync();

            try
            {
                var sourceAccount = await _db.Accounts
                    .Include(a => a.Currency)
                    .FirstOrDefaultAsync(a => a.Id == sourceAccountId && a.UserId == userId);

                if (sourceAccount == null)
                    return TransferResult.Fail("Source account not found.");

                var overLimit = CheckLimit(sourceAccount, amount);
                if (overLimit != null) return overLimit;

                var commissionRate = await GetCommissionRateAsync();
                var commission = Math.Round(amount * commissionRate, 2);
                var totalDebit = amount + commission;

                if (sourceAccount.Balance < totalDebit)
                    return await InsufficientFundsAsync(sourceAccount, totalDebit, commissionRate);

                var transfer = new Transfer
                {
                    TrackingNumber = SerialNumberGenerator.GenerateTransferTrackingNumber(),
                    Type = TransferType.MobileOmt,
                    Status = TransferStatus.Pending,
                    SourceAccountId = sourceAccount.Id,
                    DestinationAccountId = null,
                    RecipientMobile = recipientMobile,
                    RecipientName = recipientName,
                    Amount = amount,
                    ConvertedAmount = amount,  // OMT: same currency as sender
                    ExchangeRate = 1m,
                    Commission = commission,
                    SourceCurrencyCode = sourceAccount.Currency.Code,
                    DestinationCurrencyCode = sourceAccount.Currency.Code,
                    Note = note,
                    FormId = formId,
                    CreatedAt = DateTime.UtcNow,
                    CompletedAt = null,
                };

                _db.Transfers.Add(transfer);

                _db.Notifications.Add(new Notification
                {
                    UserId = userId,
                    Title = "OMT transfer initiated",
                    Message = $"You sent {sourceAccount.Currency.Symbol}{amount:N2} to " +
              $"{recipientName} ({recipientMobile}). They can pick it up at any agent. " +
              $"Tracking: {transfer.TrackingNumber}"
                });

                await _db.SaveChangesAsync();
                if (!await _db.TryTakeMoneyAsync(sourceAccount.Id, totalDebit))
                    return await InsufficientFundsAsync(sourceAccount, totalDebit, commissionRate);
                await dbTransaction.CommitAsync();

                await SendOmtEmailAsync(transfer, sourceAccount);

                return TransferResult.Ok(transfer);
            }
            catch (Exception ex)
            {
                await dbTransaction.RollbackAsync();
                return await FindSentOrFailAsync(ex, formId, userId);
            }
        }

        // ----- Checks both kinds of transfer share -----

        private static TransferResult? CheckLimit(Account source, decimal amount)
        {
            var limit = MaxTransferUsd * source.Currency.ExchangeRateToUsd;
            return amount <= limit
                ? null
                : TransferResult.Fail($"You can send up to {source.Currency.Symbol}{limit:N2} at a time.");
        }

        private async Task<TransferResult> InsufficientFundsAsync(Account source, decimal totalDebit, decimal commissionRate)
        {
            await _db.Entry(source).ReloadAsync(); // another payment may have just changed the balance
            return TransferResult.Fail(
                $"Insufficient funds. Balance: {source.Currency.Symbol}{source.Balance:N2}, " +
                $"required: {source.Currency.Symbol}{totalDebit:N2} (amount + {commissionRate * 100:0.##}% commission).");
        }

        /// <summary>
        /// The transfer that was already made with this form, if the customer pressed the button more than once.
        /// </summary>
        private async Task<TransferResult?> FindSentAsync(Guid? formId, string userId)
        {
            if (formId == null) return null;

            var sent = await _db.Transfers
                .Include(t => t.SourceAccount)
                .Include(t => t.DestinationAccount)
                .FirstOrDefaultAsync(t => t.FormId == formId && t.SourceAccount!.UserId == userId);
            return sent == null ? null : new TransferResult { Success = true, Transfer = sent, AlreadySent = true };
        }

        /// <summary>
        /// Nothing was saved. Either the same form got through a moment earlier, or something really failed.
        /// </summary>
        private async Task<TransferResult> FindSentOrFailAsync(Exception ex, Guid? formId, string userId)
        {
            _db.ChangeTracker.Clear();
            var sent = await FindSentAsync(formId, userId);
            if (sent != null) return sent;

            _logger.LogError(ex, "Transfer failed");
            return TransferResult.Fail("Something went wrong and no money was sent. Please try again.");
        }

        // ----- Email helpers -----

        private async Task SendA2AEmailsAsync(
            Transfer transfer,
            Account sourceAccount,
            Account destinationAccount)
        {
            // Look up sender + receiver users for their emails
            var sender = await _db.Users.FindAsync(sourceAccount.UserId);
            var receiver = await _db.Users.FindAsync(destinationAccount.UserId);

            if (sender?.Email != null)
            {
                var html = EmailTemplates.TransferSent(
                    transfer,
                    destinationAccount.SerialNumber);
                await _emailService.SendAsync(
                    sender.Email,
                    $"Transfer sent: {transfer.TrackingNumber}",
                    html);
            }

            if (receiver?.Email != null)
            {
                var html = EmailTemplates.TransferReceived(
                    transfer,
                    sourceAccount.SerialNumber);
                await _emailService.SendAsync(
                    receiver.Email,
                    $"You received money: {transfer.TrackingNumber}",
                    html);
            }
        }

        private async Task SendOmtEmailAsync(Transfer transfer, Account sourceAccount)
        {
            var sender = await _db.Users.FindAsync(sourceAccount.UserId);

            if (sender?.Email != null)
            {
                var recipientLabel = $"{transfer.RecipientName} ({transfer.RecipientMobile})";
                var html = EmailTemplates.TransferSent(transfer, recipientLabel);
                await _emailService.SendAsync(
                    sender.Email,
                    $"Transfer sent for cash pickup: {transfer.TrackingNumber}",
                    html);
            }
        }
    }

    public class TransferResult
    {
        public bool Success { get; set; }
        public string? ErrorMessage { get; set; }
        public Transfer? Transfer { get; set; }

        /// <summary>The same form was sent before, so this is the transfer it made then.</summary>
        public bool AlreadySent { get; set; }

        public static TransferResult Ok(Transfer transfer) =>
            new() { Success = true, Transfer = transfer };

        public static TransferResult Fail(string error) =>
            new() { Success = false, ErrorMessage = error };
    }


}