using KerzelPay.Data;
using KerzelPay.Helpers;
using KerzelPay.Models;
using Microsoft.EntityFrameworkCore;

namespace KerzelPay.Services
{
    /// <summary>
    /// Adds a finished card payment to the customer's account. The page the customer returns to and Stripe's own
    /// message both call this, sometimes at the same moment, so each payment can be recorded only once.
    /// </summary>
    public class TopUpService
    {
        private readonly ApplicationDbContext _db;
        private readonly StripeService _stripeService;
        private readonly IEmailService _emailService;
        private readonly ILogger<TopUpService> _logger;

        public TopUpService(
            ApplicationDbContext db,
            StripeService stripeService,
            IEmailService emailService,
            ILogger<TopUpService> logger)
        {
            _db = db;
            _stripeService = stripeService;
            _emailService = emailService;
            _logger = logger;
        }

        /// <summary>
        /// Returns the top-up, or null if the payment didn't go through.
        /// </summary>
        public async Task<Transfer?> CompleteAsync(string sessionId)
        {
            var session = await _stripeService.GetSessionAsync(sessionId);
            if (session.PaymentStatus != "paid") return null;

            var recorded = await FindAsync(session.Id);
            if (recorded != null) return recorded;

            var accountId = int.Parse(session.Metadata["account_id"]);
            var account = await _db.Accounts
                .Include(a => a.User)
                .FirstOrDefaultAsync(a => a.Id == accountId);

            if (account == null)
            {
                _logger.LogError("Payment {SessionId} is for account {AccountId}, which no longer exists", session.Id, accountId);
                return null;
            }

            // What the card was charged, not what the customer typed
            var amount = StripeService.FromStripeAmount(session.AmountTotal ?? 0, session.Currency);
            var currencyCode = session.Metadata["currency_code"];

            var topUp = new Transfer
            {
                TrackingNumber = SerialNumberGenerator.GenerateTransferTrackingNumber(),
                Type = TransferType.TopUp,
                Status = TransferStatus.Completed,
                DestinationAccountId = account.Id,
                Amount = amount,
                ConvertedAmount = amount,
                ExchangeRate = 1m,
                Commission = 0m,
                SourceCurrencyCode = currencyCode,
                DestinationCurrencyCode = currencyCode,
                Note = "Card top-up",
                StripeSessionId = session.Id,
                CreatedAt = DateTime.UtcNow,
                CompletedAt = DateTime.UtcNow
            };

            using var dbTransaction = await _db.Database.BeginTransactionAsync();
            try
            {
                // Record it first: StripeSessionId is unique, so a second request for the same payment stops here
                _db.Transfers.Add(topUp);
                await _db.SaveChangesAsync();
                await _db.AddMoneyAsync(account.Id, amount);
                await dbTransaction.CommitAsync();
            }
            catch (DbUpdateException)
            {
                await dbTransaction.RollbackAsync();
                _db.ChangeTracker.Clear();

                recorded = await FindAsync(session.Id);
                if (recorded == null) throw;
                return recorded;
            }

            if (account.User.Email != null)
            {
                await _emailService.SendAsync(
                    account.User.Email,
                    $"Top-up complete: {topUp.TrackingNumber}",
                    EmailTemplates.TopUpSuccess(topUp));
            }

            return topUp;
        }

        private Task<Transfer?> FindAsync(string sessionId) =>
            _db.Transfers
                .Include(t => t.DestinationAccount)
                .FirstOrDefaultAsync(t => t.StripeSessionId == sessionId);
    }
}
