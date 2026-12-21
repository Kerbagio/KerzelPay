using KerzelPay.Models;

namespace KerzelPay.Helpers
{
    /// <summary>
    /// The words pages show for a transfer's type and status.
    /// </summary>
    public static class TransferLabels
    {
        public static string Label(this TransferType type) => type switch
        {
            TransferType.AccountToAccount => "To an account",
            TransferType.MobileOmt => "Cash pickup (OMT)",
            TransferType.TopUp => "Top-up",
            TransferType.CashOut => "Cash-out",
            _ => type.ToString()
        };

        public static string BadgeClass(this TransferStatus status) => status switch
        {
            TransferStatus.Completed => "bg-success",
            TransferStatus.Pending => "bg-warning",
            TransferStatus.Failed => "bg-danger",
            _ => "bg-secondary"
        };
    }
}
