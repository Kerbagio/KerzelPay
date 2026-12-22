using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace KerzelPay.Helpers
{
    /// <summary>
    /// What an account number and a phone number look like. The pages and the REST API share these rules.
    /// </summary>
    public static class InputRules
    {
        // Small letters are accepted because the box shows them as capitals. They are saved as capitals.
        public const string AccountNumber = @"^[Kk][Pp]-\d{4}-[A-Za-z0-9]{6}$";
        public const string AccountNumberError = "Account number must look like KP-2026-XXXXXX.";

        // 20 characters at most, which is what the database keeps
        public const string Mobile = @"^\+?[0-9\s\-]{6,19}$";
        public const string MobileError = "Please enter a valid mobile number.";
    }

    /// <summary>
    /// An amount of money: more than zero, with two decimals at most. A third decimal would be rounded one way
    /// for the sender and another way for the recipient. The highest amount depends on the currency,
    /// so the services check that one.
    /// </summary>
    public class MoneyAttribute : ValidationAttribute, IClientModelValidator
    {
        private const string TooSmall = "Amount must be greater than 0.";

        protected override ValidationResult? IsValid(object? value, ValidationContext context)
        {
            if (value is not decimal amount) return ValidationResult.Success;

            if (amount <= 0)
                return new ValidationResult(TooSmall, new[] { context.MemberName! });

            if (amount != Math.Round(amount, 2))
                return new ValidationResult("Amount can have two decimals at most.", new[] { context.MemberName! });

            return ValidationResult.Success;
        }

        // Lets the browser show the first message without waiting for the server.
        // An amount with its own [Range] already has a message for that.
        public void AddValidation(ClientModelValidationContext context)
        {
            if (context.ModelMetadata.ValidatorMetadata.OfType<RangeAttribute>().Any()) return;

            context.Attributes.TryAdd("data-val", "true");
            context.Attributes.TryAdd("data-val-range", TooSmall);
            context.Attributes.TryAdd("data-val-range-min", "0.01");
        }
    }
}
