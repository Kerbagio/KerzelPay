using KerzelPay.Data;
using KerzelPay.Models;
using KerzelPay.Repositories;
using KerzelPay.Seeders;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Stripe;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using System.Globalization;
using System.Text;


// Read and write numbers the same way on every server. With Lebanese regional settings, for example,
// a fee typed as 1.5 was saved as 0.
CultureInfo.CurrentCulture = CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;

var builder = WebApplication.CreateBuilder(args);

// MVC + Razor Pages (Razor Pages needed for the Identity UI scaffolded pages)
builder.Services.AddControllersWithViews();
// ---- Swagger (API docs) ----
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Kerzel Pay API",
        Version = "v1",
        Description = "Public REST API for the Kerzel Pay money transfer platform.",
        Contact = new OpenApiContact
        {
            Name = "Anthony Kerbage & Yorgo Moukarzel",
            Email = "informationcsv@gmail.com"
        }
    });

    // JWT auth in Swagger UI
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Description = "Paste your JWT token here. Format: Bearer {token}",
        Name = "Authorization",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.ApiKey,
        Scheme = "Bearer"
    });

    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference
                {
                    Type = ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            },
            Array.Empty<string>()
        }
    });
});
builder.Services.AddRazorPages();

// EF Core + SQL Server
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("DefaultConnection")));

// Repository Pattern � register the generic repository
builder.Services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
builder.Services.AddScoped<KerzelPay.Services.StripeService>();
builder.Services.AddScoped<KerzelPay.Services.CurrencyService>();
builder.Services.AddScoped<KerzelPay.Services.TransferService>();
builder.Services.AddScoped<KerzelPay.Services.AgentCashService>();
builder.Services.AddScoped<KerzelPay.Services.TopUpService>();
builder.Services.AddScoped<KerzelPay.Services.BeneficiaryService>();
builder.Services.AddScoped<KerzelPay.Services.ChatbotService>();
builder.Services.AddScoped<KerzelPay.Services.UserContextBuilder>();
// HttpClient for the live currency-rates API (Frankfurter / ECB)
builder.Services.AddHttpClient("Frankfurter", client =>
{
    client.BaseAddress = new Uri("https://api.frankfurter.app/");
    client.Timeout = TimeSpan.FromSeconds(10);
});


builder.Services.AddHttpClient("Gemini", client =>
{
    client.BaseAddress = new Uri("https://generativelanguage.googleapis.com/");
    client.Timeout = TimeSpan.FromSeconds(30);
});



builder.Services.AddScoped<KerzelPay.Services.RateRefreshService>();
// Emails are sent in the background, so a slow mail server never keeps a page waiting
builder.Services.AddSingleton<KerzelPay.Services.SmtpEmailService>();
builder.Services.AddSingleton<KerzelPay.Services.EmailQueue>();
builder.Services.AddSingleton<KerzelPay.Services.IEmailService>(services => services.GetRequiredService<KerzelPay.Services.EmailQueue>());
builder.Services.AddHostedService(services => services.GetRequiredService<KerzelPay.Services.EmailQueue>());
builder.Services.AddTransient<Microsoft.AspNetCore.Identity.UI.Services.IEmailSender, KerzelPay.Services.IdentityEmailSender>();

builder.Services.AddScoped<KerzelPay.Services.JwtService>();

// ASP.NET Core Identity with our custom ApplicationUser + Roles
builder.Services.AddDefaultIdentity<ApplicationUser>(options =>
{
    options.SignIn.RequireConfirmedAccount = false;
    options.Password.RequireDigit = true;
    options.Password.RequiredLength = 6;
    options.Password.RequireNonAlphanumeric = false;
    options.Password.RequireUppercase = true;
    options.Password.RequireLowercase = true;
})
.AddRoles<IdentityRole>()
.AddEntityFrameworkStores<ApplicationDbContext>();

// Check the login and its roles on every request, so approving, suspending or removing someone works at once
builder.Services.Configure<SecurityStampValidatorOptions>(options => options.ValidationInterval = TimeSpan.Zero);

// ---- JWT Authentication (for the REST API) ----
// Note: Identity already added cookie auth. We add JWT as an ADDITIONAL scheme.
var authentication = builder.Services.AddAuthentication()
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"],
            ValidAudience = builder.Configuration["Jwt:Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(
                Encoding.UTF8.GetBytes(builder.Configuration["Jwt:Key"]!))
        };
        options.Events = new JwtBearerEvents
        {
            // A token outlives a deleted login, so make sure the user still exists
            OnTokenValidated = async context =>
            {
                var users = context.HttpContext.RequestServices.GetRequiredService<UserManager<ApplicationUser>>();
                if (await users.GetUserAsync(context.Principal!) == null) context.Fail("This login no longer exists.");
            }
        };
    });

// Google sign-in is optional. Adding it without keys makes every page fail, so leave its button out instead.
var googleId = builder.Configuration["Authentication:Google:ClientId"];
var googleSecret = builder.Configuration["Authentication:Google:ClientSecret"];
if (!string.IsNullOrEmpty(googleId) && !string.IsNullOrEmpty(googleSecret))
{
    authentication.AddGoogle(options =>
    {
        options.ClientId = googleId;
        options.ClientSecret = googleSecret;
        options.SaveTokens = true;
    });
}

// Stripe configuration � keys come from User Secrets (safe, never in Git)
StripeConfiguration.ApiKey = builder.Configuration["Stripe:SecretKey"];
var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

// Show a page instead of a blank screen when an address doesn't exist. The REST API answers with the code alone.
app.UseWhen(
    context => !context.Request.Path.StartsWithSegments("/api"),
    pages => pages.UseStatusCodePagesWithReExecute("/Home/Error", "?code={0}"));

// Swagger only in development (production should disable)
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(c =>
    {
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "Kerzel Pay API V1");
        c.RoutePrefix = "swagger";  // available at /swagger
    });
}


app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();

app.UseAuthentication();   // <-- must come BEFORE UseAuthorization
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.MapRazorPages();       // <-- needed for the Identity Razor pages (Login, Register, etc.)

// --- Seed roles, users, and currencies on startup ---
using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    await RoleSeeder.SeedRolesAsync(services);
    await UserSeeder.SeedUsersAsync(services);

    var context = services.GetRequiredService<ApplicationDbContext>();
    CurrencySeeder.SeedCurrencies(context);
    SettingsSeeder.SeedDefaults(context);

    // Seed demo agents
    var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
    await AgentSeeder.SeedAgentsAsync(context, userManager);

    var rateRefreshService = services.GetRequiredService<KerzelPay.Services.RateRefreshService>();
    await rateRefreshService.RefreshRatesAsync();
}

app.Run();