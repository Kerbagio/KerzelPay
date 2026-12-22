using System.ComponentModel.DataAnnotations;
using KerzelPay.Data;
using KerzelPay.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace KerzelPay.Areas.Identity.Pages.Account.Manage
{
    /// <summary>
    /// Replaces Identity's own page, which deletes the user without checking anything.
    /// The database refuses that once the user has a transfer, so they got an error page.
    /// </summary>
    public class DeletePersonalDataModel : PageModel
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly SignInManager<ApplicationUser> _signInManager;
        private readonly ApplicationDbContext _db;
        private readonly string _superAdminEmail;

        public DeletePersonalDataModel(
            UserManager<ApplicationUser> userManager,
            SignInManager<ApplicationUser> signInManager,
            ApplicationDbContext db,
            IConfiguration configuration)
        {
            _userManager = userManager;
            _signInManager = signInManager;
            _db = db;
            _superAdminEmail = configuration["SuperAdmin:Email"] ?? "admin@kerzelpay.com";
        }

        [BindProperty]
        public InputModel Input { get; set; } = new();

        public bool RequirePassword { get; set; }

        /// <summary>Why the login can't be deleted now, or null if it can.</summary>
        public string? Blocker { get; set; }

        public class InputModel
        {
            [DataType(DataType.Password)]
            public string? Password { get; set; }
        }

        public async Task<IActionResult> OnGetAsync()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return NotFound();

            await LoadAsync(user);
            return Page();
        }

        public async Task<IActionResult> OnPostAsync()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return NotFound();

            await LoadAsync(user);
            if (Blocker != null) return Page();

            if (RequirePassword && !await _userManager.CheckPasswordAsync(user, Input.Password ?? string.Empty))
            {
                ModelState.AddModelError(string.Empty, "Incorrect password.");
                return Page();
            }

            var result = await _userManager.DeleteAsync(user);
            if (!result.Succeeded)
            {
                foreach (var error in result.Errors)
                    ModelState.AddModelError(string.Empty, error.Description);
                return Page();
            }

            await _signInManager.SignOutAsync();
            return Redirect("~/");
        }

        private async Task LoadAsync(ApplicationUser user)
        {
            RequirePassword = await _userManager.HasPasswordAsync(user);
            Blocker = await FindBlockerAsync(user);
        }

        private async Task<string?> FindBlockerAsync(ApplicationUser user)
        {
            if (string.Equals(user.Email, _superAdminEmail, StringComparison.OrdinalIgnoreCase))
                return "The super admin can't be deleted.";

            if (await _db.Accounts.AnyAsync(a => a.UserId == user.Id && a.Balance > 0))
                return "You still have money in an account. Send it to someone first, then come back.";

            if (await _db.Transfers.AnyAsync(t => t.SourceAccount != null
                                               && t.SourceAccount.UserId == user.Id
                                               && t.Status == TransferStatus.Pending))
                return "Some cash you sent hasn't been collected yet. Come back once it has.";

            if (await _db.Transfers.AnyAsync(t => t.Agent != null && t.Agent.UserId == user.Id))
                return "You handled transfers as an agent, so your record has to stay. " +
                       "An admin can suspend your store instead.";

            if (await _db.Transfers.AnyAsync(t => (t.SourceAccount != null && t.SourceAccount.UserId == user.Id)
                                               || (t.DestinationAccount != null && t.DestinationAccount.UserId == user.Id)))
                return "You have past transfers, so an admin has to delete your login. " +
                       "That way the other people keep their history.";

            return null;
        }
    }
}
