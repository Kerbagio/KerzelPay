using System.Net;
using KerzelPay.Helpers;
using KerzelPay.Models;

namespace KerzelPay.Services
{
    /// <summary>
    /// Names are typed by people, so encode them. Otherwise a name typed as HTML becomes a working link in our email.
    /// </summary>
    public static class EmailTemplates
    {
        private const string BrandColor = "#0066FF";
        private const string AccentColor = "#0B7A55";

        private static string Wrapper(string title, string contentHtml) => $@"
<!DOCTYPE html>
<html>
<head><meta charset='utf-8'><title>{title}</title></head>
<body style='margin:0; padding:0; font-family: -apple-system, BlinkMacSystemFont, sans-serif; background:#f4f4f7;'>
    <div style='max-width:600px; margin:30px auto; background:#fff; border-radius:8px; overflow:hidden; box-shadow:0 2px 4px rgba(0,0,0,0.05);'>
        <div style='background:{BrandColor}; color:#fff; padding:24px; text-align:center;'>
            <h1 style='margin:0; font-size:24px;'>Kerzel Pay</h1>
        </div>
        <div style='padding:32px;'>
            {contentHtml}
        </div>
        <div style='background:#f8f9fa; padding:16px; text-align:center; color:#6c757d; font-size:12px;'>
            This is an automated message from Kerzel Pay.<br/>
            Do not reply directly to this email.
        </div>
    </div>
</body>
</html>";

        public static string TransferSent(Transfer transfer, string recipientLabel)
        {
            var body = $@"
                <h2 style='color:{BrandColor}; margin-top:0;'>Transfer sent</h2>
                <p>Hi,</p>
                <p>Here are the details of your transfer.</p>

                <table style='width:100%; border-collapse:collapse; margin:20px 0;'>
                    <tr><td style='padding:8px 0; color:#6c757d;'>Amount</td>
                        <td style='padding:8px 0; text-align:right;'><strong>{transfer.SourceCurrencyCode} {transfer.Amount:N2}</strong></td></tr>
                    <tr><td style='padding:8px 0; color:#6c757d;'>To</td>
                        <td style='padding:8px 0; text-align:right;'>{WebUtility.HtmlEncode(recipientLabel)}</td></tr>
                    <tr><td style='padding:8px 0; color:#6c757d;'>Commission</td>
                        <td style='padding:8px 0; text-align:right;'>{transfer.SourceCurrencyCode} {transfer.Commission:N2}</td></tr>
                    <tr><td style='padding:8px 0; color:#6c757d;'>Tracking number</td>
                        <td style='padding:8px 0; text-align:right;'><code>{transfer.TrackingNumber}</code></td></tr>
                    <tr><td style='padding:8px 0; color:#6c757d;'>Date</td>
                        <td style='padding:8px 0; text-align:right;'>{transfer.CreatedAt.ToBeirut():dd MMM yyyy HH:mm}</td></tr>
                </table>

                <p style='color:#6c757d; font-size:14px;'>You can track this transfer anytime using the tracking number above.</p>";

            return Wrapper("Transfer sent", body);
        }

        public static string TransferReceived(Transfer transfer, string senderLabel)
        {
            var body = $@"
                <h2 style='color:{AccentColor}; margin-top:0;'>You received money</h2>
                <p>Hi,</p>
                <p>The money is in your account.</p>

                <div style='background:#d1e7dd; color:#0f5132; padding:16px; border-radius:6px; text-align:center; margin:20px 0;'>
                    <div style='font-size:28px; font-weight:bold;'>{transfer.DestinationCurrencyCode} {transfer.ConvertedAmount:N2}</div>
                </div>

                <table style='width:100%; border-collapse:collapse; margin:20px 0;'>
                    <tr><td style='padding:8px 0; color:#6c757d;'>From</td>
                        <td style='padding:8px 0; text-align:right;'>{WebUtility.HtmlEncode(senderLabel)}</td></tr>
                    <tr><td style='padding:8px 0; color:#6c757d;'>Tracking number</td>
                        <td style='padding:8px 0; text-align:right;'><code>{transfer.TrackingNumber}</code></td></tr>
                    <tr><td style='padding:8px 0; color:#6c757d;'>Date</td>
                        <td style='padding:8px 0; text-align:right;'>{transfer.CompletedAt?.ToBeirut():dd MMM yyyy HH:mm}</td></tr>
                </table>";

            return Wrapper("Money received", body);
        }

        public static string TopUpSuccess(Transfer transfer)
        {
            var body = $@"
                <h2 style='color:{AccentColor}; margin-top:0;'>Top-up complete</h2>
                <p>Hi,</p>
                <p>The money is in your account.</p>

                <div style='background:#d1e7dd; color:#0f5132; padding:16px; border-radius:6px; text-align:center; margin:20px 0;'>
                    <div style='font-size:28px; font-weight:bold;'>+{transfer.SourceCurrencyCode} {transfer.Amount:N2}</div>
                </div>

                <p><strong>Tracking number:</strong> <code>{transfer.TrackingNumber}</code></p>
                <p><strong>Date:</strong> {transfer.CompletedAt?.ToBeirut():dd MMM yyyy HH:mm}</p>";

            return Wrapper("Top-up complete", body);
        }

        public static string Welcome(string firstName)
        {
            var body = $@"
                <h2 style='color:{BrandColor}; margin-top:0;'>Welcome to Kerzel Pay, {WebUtility.HtmlEncode(firstName)}</h2>
                <p>Your account is ready. You can now:</p>
                <ul style='line-height:1.8;'>
                    <li>Open accounts in different currencies</li>
                    <li>Top up by card, or with cash at an agent</li>
                    <li>Send money to an account or a phone number</li>
                    <li>Follow each transfer with its tracking number</li>
                </ul>
                <p style='color:#6c757d;'>The Kerzel Pay team</p>";

            return Wrapper("Welcome to Kerzel Pay", body);
        }
    }
}