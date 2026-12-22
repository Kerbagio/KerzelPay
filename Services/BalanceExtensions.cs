using KerzelPay.Data;
using Microsoft.EntityFrameworkCore;

namespace KerzelPay.Services
{
    /// <summary>
    /// Changes a balance in a single database statement. Reading it, changing it here and saving it back
    /// loses money when two payments happen at the same moment.
    /// </summary>
    public static class BalanceExtensions
    {
        /// <summary>
        /// Takes money out if the account has enough. If it doesn't, nothing changes and this returns false.
        /// </summary>
        public static async Task<bool> TryTakeMoneyAsync(this ApplicationDbContext db, int accountId, decimal amount)
        {
            var changed = await db.Accounts
                .Where(a => a.Id == accountId && a.Balance >= amount)
                .ExecuteUpdateAsync(s => s.SetProperty(a => a.Balance, a => a.Balance - amount));
            return changed == 1;
        }

        public static async Task AddMoneyAsync(this ApplicationDbContext db, int accountId, decimal amount)
        {
            await db.Accounts
                .Where(a => a.Id == accountId)
                .ExecuteUpdateAsync(s => s.SetProperty(a => a.Balance, a => a.Balance + amount));
        }
    }
}
