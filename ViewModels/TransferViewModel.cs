using System.ComponentModel.DataAnnotations;
using KerzelPay.Helpers;

namespace KerzelPay.ViewModels
{
    public enum TransferMode
    {
        Beneficiary = 1,   // Pick from saved beneficiary list
        DirectAccount = 2, // Type a Kerzel Pay account number directly
        DirectMobile = 3   // Type a mobile number directly (OMT-style)
    }

    public class TransferViewModel : IValidatableObject
    {
        [Required(ErrorMessage = "Please select a source account.")]
        [Display(Name = "Send from")]
        public int SourceAccountId { get; set; }

        [Required]
        public TransferMode Mode { get; set; } = TransferMode.Beneficiary;

        // -- Mode 1: pick a beneficiary --
        [Display(Name = "Beneficiary")]
        public int? BeneficiaryId { get; set; }

        // -- Mode 2: direct account number --
        [Display(Name = "Destination account number")]
        [RegularExpression(InputRules.AccountNumber, ErrorMessage = InputRules.AccountNumberError)]
        public string? DestinationSerial { get; set; }

        // -- Mode 3: direct mobile --
        [Display(Name = "Recipient mobile")]
        [RegularExpression(InputRules.Mobile, ErrorMessage = InputRules.MobileError)]
        public string? RecipientMobile { get; set; }

        [Display(Name = "Recipient name")]
        [StringLength(100)]
        public string? RecipientName { get; set; }

        // -- Common --
        [Required(ErrorMessage = "Please enter an amount.")]
        [Money]
        [DataType(DataType.Currency)]
        public decimal Amount { get; set; }

        [StringLength(250)]
        public string? Note { get; set; }

        /// <summary>Made when the form is shown, so pressing the button twice is recognised as one request.</summary>
        public Guid FormId { get; set; } = Guid.NewGuid();

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            switch (Mode)
            {
                case TransferMode.Beneficiary:
                    if (BeneficiaryId == null || BeneficiaryId <= 0)
                        yield return new ValidationResult(
                            "Please select a beneficiary.",
                            new[] { nameof(BeneficiaryId) });
                    break;

                case TransferMode.DirectAccount:
                    if (string.IsNullOrWhiteSpace(DestinationSerial))
                        yield return new ValidationResult(
                            "Please enter the destination account number.",
                            new[] { nameof(DestinationSerial) });
                    break;

                case TransferMode.DirectMobile:
                    if (string.IsNullOrWhiteSpace(RecipientMobile))
                        yield return new ValidationResult(
                            "Please enter the recipient's mobile number.",
                            new[] { nameof(RecipientMobile) });
                    if (string.IsNullOrWhiteSpace(RecipientName))
                        yield return new ValidationResult(
                            "Please enter the recipient's name.",
                            new[] { nameof(RecipientName) });
                    break;
            }
        }
    }
}