using Dapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.AspNetCore.Http;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace StudentRegistrationApp.Controllers
{
   
    public class FeeController : Controller
    {
        private readonly string _conn = @"Server=(localdb)\MSSQLLocalDB;Database=StudentRegistrationDB;Trusted_Connection=True;";

        public async Task<IActionResult> Index()
        {
            // Add this line to signal the layout to hide the menu
            ViewData["HideAdminMenu"] = true;

            try
            {
                using (var db = new SqlConnection(_conn))
                {
                    // Ensure the Amount column exists
                    await db.ExecuteAsync(@"
                        IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('Subjects') AND name = 'Amount')
                        BEGIN
                            ALTER TABLE Subjects ADD Amount DECIMAL(18, 2) DEFAULT 0;
                        END");

                    string sql = "SELECT Id, SubjectName, Amount FROM [dbo].[Subjects] ORDER BY SubjectName ASC";
                    var subjects = await db.QueryAsync<dynamic>(sql);

                    return View(subjects);
                }
            }
            catch (Exception ex)
            {
                // In a production app, you might use a logger here
                return Content("Error loading fees: " + ex.Message);
            }
        }

        [HttpPost]
        public async Task<IActionResult> UpdateFee(int subjectId, decimal amount)
        {
            try
            {
                using (var db = new SqlConnection(_conn))
                {
                    string sql = "UPDATE [dbo].[Subjects] SET Amount = @Amount WHERE Id = @Id";
                    await db.ExecuteAsync(sql, new { Amount = amount, Id = subjectId });

                    TempData["Success"] = "Fee updated successfully.";
                    return RedirectToAction(nameof(Index));
                }
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Update failed: " + ex.Message;
                return RedirectToAction(nameof(Index));
            }
        }
    }
}