using Dapper;
using Microsoft.AspNetCore.Mvc;
using System.Data;
using Microsoft.Data.SqlClient;

namespace StudentRegistrationApp.Controllers
{
    public class PlacementController : Controller
    {
        private readonly IConfiguration _config;

        public PlacementController(IConfiguration config)
        {
            _config = config;
        }

        private IDbConnection CreateConnection() =>
            new SqlConnection(_config.GetConnectionString("DefaultConnection"));


        public async Task<IActionResult> Index()
        {
            var userName = HttpContext.Session.GetString("UserName");
            if (userName == null)
                return RedirectToAction("Login", "Auth");

            using var db = CreateConnection();

            
            var account = await db.QueryFirstOrDefaultAsync(
                @"SELECT Id, FullName, Email, MobileNumber
                  FROM   StudentAccounts
                  WHERE  FullName = @UserName",
                new { UserName = userName });

            if (account == null)
            {
                TempData["Error"] = "Account not found. Please login again.";
                SetEmptyViewBag();
                return View();
            }

            int accountId = (int)account.Id;

            var academic = await db.QueryFirstOrDefaultAsync(
                @"SELECT TOP 1 sa.SemesterId, sa.Marks, sem.SemesterName
                  FROM   StudentAcademics sa
                  LEFT JOIN Semesters sem ON sem.Id = sa.SemesterId
                  WHERE  sa.StudentId = @StudentId
                  ORDER BY sa.SemesterId DESC",
                new { StudentId = accountId });

            int semesterId = academic != null && academic.SemesterId != null ? (int)academic.SemesterId : 0;
            string semName = academic?.SemesterName != null ? (string)academic.SemesterName : "";

            int semNumber = 0;
            var parts = semName.Trim().Split(' ');
            if (parts.Length > 0)
                int.TryParse(parts[^1], out semNumber);

            
            if (semNumber == 0 && semesterId > 0)
                semNumber = semesterId;

            bool isEligibleYear = semNumber >= 5;

            
            var avgMarks = await db.ExecuteScalarAsync<double>(
                @"SELECT ISNULL(AVG(CAST(Marks AS FLOAT)), 0)
                  FROM   StudentAcademics
                  WHERE  StudentId = @StudentId
                    AND  Marks IS NOT NULL
                    AND  Marks > 0",
                new { StudentId = accountId });

            avgMarks = Math.Round(avgMarks, 2);

          
            var fees = (await db.QueryAsync(
                @"SELECT FeeName, Amount, IsPaid, PaidAt, ApprovalStatus
                  FROM   StudentFees
                  WHERE  StudentId  = @StudentId
                    AND  SemesterId = @SemesterId",
                new { StudentId = accountId, SemesterId = semesterId }))
                .ToList();

            decimal totalFee = fees.Any() ? fees.Sum(f => (decimal)f.Amount) : 0;
            int paidCount = fees.Count(f => f.IsPaid != null && (bool)f.IsPaid);
            bool allFeesPaid = fees.Any() && paidCount == fees.Count;

          
            var allCompanies = (await db.QueryAsync(
                @"SELECT Id, CompanyName, Industry, Location,
                         MinPercentage, PackageLPA, Description
                  FROM   PlacementCompanies
                  WHERE  IsActive = 1
                  ORDER BY MinPercentage DESC, CompanyName ASC"))
                .ToList();

            
            List<dynamic> eligible;
            string tier;

            if (avgMarks >= 75)
            {
                eligible = allCompanies;
                tier = "Tier 1 (75% & above)";
            }
            else if (avgMarks >= 60)
            {
                eligible = allCompanies.Where(c => (double)c.MinPercentage < 75).ToList();
                tier = "Tier 2 (60% – 74%)";
            }
            else
            {
                eligible = allCompanies.Where(c => (double)c.MinPercentage < 60).ToList();
                tier = "Tier 3 (Below 60%)";
            }

            ViewBag.IsEligibleYear = isEligibleYear;
            ViewBag.StudentName = (string)account.FullName;
            ViewBag.RegNo = (string)account.Email;
            ViewBag.SemesterName = semName != "" ? semName : semesterId > 0 ? $"Semester {semNumber}" : "Not Enrolled";
            ViewBag.SemesterNumber = semNumber;
            ViewBag.SemesterId = semesterId;
            ViewBag.AvgMarks = avgMarks;
            ViewBag.Tier = tier;
            ViewBag.Companies = eligible;
            ViewBag.AllCompanies = allCompanies;
            ViewBag.Fees = fees;
            ViewBag.TotalFee = totalFee;
            ViewBag.PaidCount = paidCount;
            ViewBag.AllFeesPaid = allFeesPaid;

            return View();
        }

        
        public async Task<IActionResult> AdminIndex()
        {
            if (HttpContext.Session.GetString("AdminAuth") != "true")
                return RedirectToAction("Login", "Admin");

            using var db = CreateConnection();

            var companies = (await db.QueryAsync(
                @"SELECT Id, CompanyName, Industry, Location,
                         MinPercentage, PackageLPA, Description,
                         IsActive, CreatedAt
                  FROM   PlacementCompanies
                  ORDER BY MinPercentage DESC, CompanyName ASC"))
                .ToList();

            ViewBag.Companies = companies;
            ViewBag.TotalCount = companies.Count;
            ViewBag.Tier1Count = companies.Count(c => (double)c.MinPercentage >= 75);
            ViewBag.Tier2Count = companies.Count(c => (double)c.MinPercentage >= 60 && (double)c.MinPercentage < 75);
            ViewBag.Tier3Count = companies.Count(c => (double)c.MinPercentage < 60);

            return View();
        }

        // ─── ADMIN: Add company ───────────────────────────────────────────────────

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(string companyName, string industry, string location,
                                                 double minPercentage, string? packageLPA,
                                                 string? description, bool isActive = true)
        {
            if (HttpContext.Session.GetString("AdminAuth") != "true")
                return RedirectToAction("Login", "Admin");

            if (string.IsNullOrWhiteSpace(companyName))
            {
                TempData["Error"] = "Company name is required.";
                return RedirectToAction("AdminIndex");
            }

            using var db = CreateConnection();

            await db.ExecuteAsync(
                @"INSERT INTO PlacementCompanies
                    (CompanyName, Industry, Location, MinPercentage, PackageLPA, Description, IsActive, CreatedAt)
                  VALUES
                    (@CompanyName, @Industry, @Location, @MinPercentage, @PackageLPA, @Description, @IsActive, @CreatedAt)",
                new
                {
                    CompanyName = companyName.Trim(),
                    Industry = industry?.Trim() ?? "",
                    Location = location?.Trim() ?? "",
                    MinPercentage = minPercentage,
                    PackageLPA = packageLPA?.Trim(),
                    Description = description?.Trim(),
                    IsActive = isActive,
                    CreatedAt = DateTime.Now
                });

            TempData["Success"] = $"Company '{companyName.Trim()}' added successfully!";
            return RedirectToAction("AdminIndex");
        }

        // ─── ADMIN: Edit company ──────────────────────────────────────────────────

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, string companyName, string industry,
                                               string location, double minPercentage,
                                               string? packageLPA, string? description,
                                               bool isActive = true)
        {
            if (HttpContext.Session.GetString("AdminAuth") != "true")
                return RedirectToAction("Login", "Admin");

            using var db = CreateConnection();

            await db.ExecuteAsync(
                @"UPDATE PlacementCompanies
                  SET CompanyName   = @CompanyName,
                      Industry      = @Industry,
                      Location      = @Location,
                      MinPercentage = @MinPercentage,
                      PackageLPA    = @PackageLPA,
                      Description   = @Description,
                      IsActive      = @IsActive
                  WHERE Id = @Id",
                new
                {
                    Id = id,
                    CompanyName = companyName.Trim(),
                    Industry = industry?.Trim() ?? "",
                    Location = location?.Trim() ?? "",
                    MinPercentage = minPercentage,
                    PackageLPA = packageLPA?.Trim(),
                    Description = description?.Trim(),
                    IsActive = isActive
                });

            TempData["Success"] = "Company updated successfully!";
            return RedirectToAction("AdminIndex");
        }

        // ─── ADMIN: Delete company ────────────────────────────────────────────────

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(int id)
        {
            if (HttpContext.Session.GetString("AdminAuth") != "true")
                return RedirectToAction("Login", "Admin");

            using var db = CreateConnection();

            var name = await db.ExecuteScalarAsync<string>(
                "SELECT CompanyName FROM PlacementCompanies WHERE Id = @Id",
                new { Id = id });

            await db.ExecuteAsync(
                "DELETE FROM PlacementCompanies WHERE Id = @Id",
                new { Id = id });

            TempData["Success"] = $"'{name}' removed successfully.";
            return RedirectToAction("AdminIndex");
        }

        // ─── ADMIN: Toggle Active / Inactive ─────────────────────────────────────

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleStatus(int id)
        {
            if (HttpContext.Session.GetString("AdminAuth") != "true")
                return RedirectToAction("Login", "Admin");

            using var db = CreateConnection();

            await db.ExecuteAsync(
                @"UPDATE PlacementCompanies
                  SET IsActive = CASE WHEN IsActive = 1 THEN 0 ELSE 1 END
                  WHERE Id = @Id",
                new { Id = id });

            TempData["Success"] = "Company status updated.";
            return RedirectToAction("AdminIndex");
        }

        // ─── HELPER ───────────────────────────────────────────────────────────────

        private void SetEmptyViewBag()
        {
            ViewBag.IsEligibleYear = false;
            ViewBag.StudentName = "";
            ViewBag.RegNo = "";
            ViewBag.SemesterName = "";
            ViewBag.SemesterNumber = 0;
            ViewBag.AvgMarks = 0.0;
            ViewBag.Tier = "";
            ViewBag.Companies = new List<dynamic>();
            ViewBag.AllCompanies = new List<dynamic>();
        }
    }
}
