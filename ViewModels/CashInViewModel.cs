using System.ComponentModel.DataAnnotations;
using KerzelPay.Helpers;

namespace KerzelPay.ViewModels
{
    public class CashInViewModel
    {
        [Required(ErrorMessage = "Customer's account number is required.")]
        [Display(Name = "Customer account number")]
        [RegularExpression(InputRules.AccountNumber, ErrorMessage = InputRules.AccountNumberError)]
        public string CustomerAccountSerial { get; set; } = string.Empty;

        [Required(ErrorMessage = "Amount is required.")]
        [Money]
        public decimal Amount { get; set; }

        [StringLength(250)]
        [Display(Name = "Note (optional)")]
        public string? Note { get; set; }

        /// <summary>Made when the form is shown, so pressing the button twice is recognised as one request.</summary>
        public Guid FormId { get; set; } = Guid.NewGuid();
    }
}