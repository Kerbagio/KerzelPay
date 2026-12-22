using KerzelPay.Models;
using KerzelPay.Repositories;
using Microsoft.AspNetCore.Mvc;

namespace KerzelPay.Controllers
{
    public class HomeController : Controller
    {
        private readonly IRepository<Currency> _currencyRepo;
        private readonly IRepository<AppSetting> _settingRepo;

        public HomeController(IRepository<Currency> currencyRepo, IRepository<AppSetting> settingRepo)
        {
            _currencyRepo = currencyRepo;
            _settingRepo = settingRepo;
        }

        public async Task<IActionResult> Index()
        {
            var currencies = await _currencyRepo.GetAllAsync();
            ViewBag.Currencies = currencies.Where(c => c.IsActive);

            // The fee the admin set, or 1% if there is none yet (same as TransferService)
            var settings = await _settingRepo.GetAllAsync();
            var fee = settings.FirstOrDefault(s => s.Key == "CommissionPercent")?.Value;
            ViewBag.FeePercent = decimal.TryParse(fee, out var percent) ? percent : 1m;
            return View();
        }

        public IActionResult Privacy()
        {
            return View();
        }

        public IActionResult Calculator()
        {
            return View();
        }
    }
}