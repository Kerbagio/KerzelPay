using KerzelPay.Data;
using Microsoft.EntityFrameworkCore;

namespace KerzelPay.Services
{
    /// <summary>
    /// The rules for a beneficiary. Adding one, editing one and the REST API all check them here.
    /// </summary>
    public class BeneficiaryService
    {
        private readonly ApplicationDbContext _db;

        public BeneficiaryService(ApplicationDbContext db)
        {
            _db = db;
        }

        /// <summary>
        /// Returns why these details can't be saved, or null if they can.
        /// </summary>
        public async Task<string?> FindProblemAsync(string userId, string? accountNumber, string? mobile, int? editingId = null)
        {
            if (accountNumber != null &&
                await _db.Accounts.AnyAsync(a => a.SerialNumber == accountNumber && a.UserId == userId))
            {
                return "You cannot add your own account as a beneficiary.";
            }

            var duplicate = await _db.Beneficiaries.AnyAsync(b =>
                b.UserId == userId &&
                b.Id != editingId &&
                ((accountNumber != null && b.AccountSerialNumber == accountNumber) ||
                 (mobile != null && b.MobileNumber == mobile)));

            return duplicate ? "This beneficiary already exists in your list." : null;
        }
    }
}
