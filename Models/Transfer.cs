using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace KerzelPay.Models
{
    public enum TransferType
    {
        AccountToAccount = 1,
        MobileOmt = 2,
        TopUp = 3,         // Stripe top-up
        CashOut = 4        // Agent cash-out
    }

    public enum TransferStatus
    {
        Pending = 1,
        Completed = 2,
        Failed = 3,
        Cancelled = 4
    }

    public class Transfer
    {
        public int Id { get; set; }

        // Unique tracking number (e.g. TRX-20260315-ABC123)
        [Required, MaxLength(40)]
        public string TrackingNumber { get; set; } = string.Empty;

        public TransferType Type { get; set; }
        public TransferStatus Status { get; set; } = TransferStatus.Pending;

        // Sender (the user initiating)
        public int? SourceAccountId { get; set; }
        public Account? SourceAccount { get; set; }

        // Destination — either an Account (A2A) OR Mobile/Name (OMT)
        public int? DestinationAccountId { get; set; }
        public Account? DestinationAccount { get; set; }

        [MaxLength(20)]
        public string? RecipientMobile { get; set; }

        [MaxLength(100)]
        public string? RecipientName { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal Amount { get; set; }              // In source currency

        [Column(TypeName = "decimal(18,2)")]
        public decimal ConvertedAmount { get; set; }     // In destination currency

        // 12 decimals, because 1 Lebanese pound is about 0.000011 dollars
        [Column(TypeName = "decimal(24,12)")]
        public decimal ExchangeRate { get; set; } = 1m;

        [Column(TypeName = "decimal(18,2)")]
        public decimal Commission { get; set; } = 0m;

        [MaxLength(3)]
        public string SourceCurrencyCode { get; set; } = string.Empty;

        [MaxLength(3)]
        public string DestinationCurrencyCode { get; set; } = string.Empty;

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? CompletedAt { get; set; }

        [MaxLength(250)]
        public string? Note { get; set; }

        // If processed by an agent (cash-in/out)
        public int? AgentId { get; set; }
        public Agent? Agent { get; set; }

        // The ID the agent checked at a cash pickup. Kept for compliance and never shown to customers.
        [MaxLength(50)]
        public string? RecipientIdProof { get; set; }

        // The card payment behind a top-up. Unique, so one payment is never added twice.
        [MaxLength(255)]
        public string? StripeSessionId { get; set; }

        // The form it was sent with. Unique, so pressing the button twice doesn't send it twice.
        public Guid? FormId { get; set; }
    }
}