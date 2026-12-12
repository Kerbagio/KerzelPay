using KerzelPay.Constants;
using KerzelPay.Models;
using Microsoft.AspNetCore.Identity;

namespace KerzelPay.Seeders
{
    public static class UserSeeder
    {
        // These passwords are in a public repo, so they may only ever work in Development.
        private const string DEMO_ADMIN_PASSWORD = "Admin@123";
        private const string DEMO_USER_PASSWORD = "User@123";
        private const string DEMO_AGENT_PASSWORD = "Agent@123";

        private const string ADMIN_EMAIL = "admin@kerzelpay.com";

        private static readonly (string Email, string First, string Last, string Password, string[] Roles)[] DemoAccounts =
        {
            ("user@kerzelpay.com",   "John",      "Doe",     DEMO_USER_PASSWORD,  new[] { Roles.User }),
            ("agent1@kerzelpay.com", "Hamra",     "Express", DEMO_AGENT_PASSWORD, new[] { Roles.User, Roles.Agent }),
            ("agent2@kerzelpay.com", "Achrafieh", "Pay",     DEMO_AGENT_PASSWORD, new[] { Roles.User, Roles.Agent }),
            ("agent3@kerzelpay.com", "Jounieh",   "Cash",    DEMO_AGENT_PASSWORD, new[] { Roles.User, Roles.Agent }),
        };

        public static async Task SeedUsersAsync(IServiceProvider serviceProvider)
        {
            var userManager = serviceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var isDevelopment = serviceProvider.GetRequiredService<IHostEnvironment>().IsDevelopment();
            var logger = serviceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("KerzelPay.Seeders.UserSeeder");

            if (!isDevelopment)
            {
                // A database copied from a developer's PC still has the public passwords
                await RemovePublicPasswordAsync(userManager, logger, ADMIN_EMAIL, DEMO_ADMIN_PASSWORD);
                foreach (var demo in DemoAccounts)
                    await RemovePublicPasswordAsync(userManager, logger, demo.Email, demo.Password);
            }

            // --- Admin: a live site must bring its own password (Seed:AdminPassword) ---
            var adminPassword = serviceProvider.GetRequiredService<IConfiguration>()["Seed:AdminPassword"];
            if (string.IsNullOrWhiteSpace(adminPassword))
                adminPassword = isDevelopment ? DEMO_ADMIN_PASSWORD : null;
            else if (!isDevelopment && adminPassword == DEMO_ADMIN_PASSWORD)
                adminPassword = null;

            await SeedAdminAsync(userManager, logger, adminPassword);

            // --- Demo user and agents (Beirut area): Development only ---
            if (!isDevelopment) return;

            foreach (var demo in DemoAccounts)
            {
                if (await userManager.FindByEmailAsync(demo.Email) == null)
                    await CreateAsync(userManager, logger, demo.Email, demo.First, demo.Last, demo.Password, demo.Roles);
            }
        }

        private static async Task SeedAdminAsync(
            UserManager<ApplicationUser> userManager, ILogger logger, string? password)
        {
            var admin = await userManager.FindByEmailAsync(ADMIN_EMAIL);
            if (admin != null && await userManager.HasPasswordAsync(admin)) return;

            if (password == null)
            {
                logger.LogWarning(
                    "The admin account has no password, so nobody can log in as admin. Set Seed:AdminPassword to one that isn't public, then restart.");
                return;
            }

            if (admin == null)
                await CreateAsync(userManager, logger, ADMIN_EMAIL, "Kerzel", "Admin", password, Roles.Admin);
            else
                LogIfFailed(logger, ADMIN_EMAIL, await userManager.AddPasswordAsync(admin, password));
        }

        private static async Task CreateAsync(
            UserManager<ApplicationUser> userManager, ILogger logger,
            string email, string first, string last, string password, params string[] roles)
        {
            var user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                FirstName = first,
                LastName = last,
                EmailConfirmed = true
            };

            var result = await userManager.CreateAsync(user, password);
            LogIfFailed(logger, email, result);
            if (result.Succeeded)
                await userManager.AddToRolesAsync(user, roles);
        }

        // Without a password the account can't be logged into, but its history stays
        private static async Task RemovePublicPasswordAsync(
            UserManager<ApplicationUser> userManager, ILogger logger, string email, string publicPassword)
        {
            var user = await userManager.FindByEmailAsync(email);
            if (user == null || !await userManager.CheckPasswordAsync(user, publicPassword)) return;

            var result = await userManager.RemovePasswordAsync(user);

            // Never go live with a password that anyone can read on GitHub
            if (!result.Succeeded)
                throw new InvalidOperationException($"Could not remove the public password from {email}.");

            logger.LogWarning("Removed the public demo password from {Email}", email);
        }

        private static void LogIfFailed(ILogger logger, string email, IdentityResult result)
        {
            if (!result.Succeeded)
                logger.LogError("Could not set up {Email}: {Errors}",
                    email, string.Join(" ", result.Errors.Select(e => e.Description)));
        }
    }
}
