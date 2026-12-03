using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using CareerAI.Models;
using CareerAI.Data;
using Microsoft.EntityFrameworkCore;

namespace CareerAI.Controllers;

public class HomeController : Controller
{
    private readonly ApplicationDbContext _db;
    public HomeController(ApplicationDbContext db) => _db = db;

    public async Task<IActionResult> Index()
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            if (User.IsInRole("Admin")) return RedirectToAction("Index", "Admin");
            if (User.IsInRole("Mentor")) return RedirectToAction("Index", "Mentor");
            return RedirectToAction("Index", "Student");
        }
        ViewBag.CareerCount = await _db.CareerRoles.CountAsync(c => c.IsActive);
        ViewBag.Careers = await _db.CareerRoles.Where(c => c.IsActive).ToListAsync();
        return View();
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
