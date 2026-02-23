using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.SqlClient; // Fixes the SqlConnection error
using Dapper;                   // Ensure Dapper is also installed
using System;
using System.Linq;
using System.Threading.Tasks;
using System.Collections.Generic;

namespace StudentRegistrationApp.Controllers
{
    public class AdminController : AdminBaseController
    {
        private readonly string _conn = @"Server=(localdb)\MSSQLLocalDB;Database=StudentRegistrationDB;Trusted_Connection=True;";

        [Microsoft.AspNetCore.Authorization.AllowAnonymous]
        public IActionResult Login() => View();

        [HttpPost]
        [Microsoft.AspNetCore.Authorization.AllowAnonymous]
        [HttpPost]
        public IActionResult Login(string email, string password)
        {
           
            if (email == "admin@gmail.com" && password == "Admin@123")
            {
               
                HttpContext.Session.SetString("AdminAuth", "true");
                HttpContext.Session.SetString("AdminUser", "Administrator");

                return RedirectToAction("Dashboard", "Admin");
            }
            else
            {
               
                ViewBag.ErrorMessage = "Access Denied: Invalid Admin Credentials.";
                return View();
            }
        }

        public IActionResult Logout()
        {
            HttpContext.Session.Remove("AdminAuth");
            return RedirectToAction("Login");
        }

        public async Task<IActionResult> Dashboard(int? selectedYear)
        {
            return await GetStudentData(null, selectedYear);
        }

       
        public async Task<IActionResult> ApprovedList(int? selectedYear)
        {
            return await GetStudentData(1, selectedYear);
        }

        public async Task<IActionResult> RejectedList(int? selectedYear)
        {
            return await GetStudentData(2, selectedYear);
        }

  
        private async Task<IActionResult> GetStudentData(int? statusFilter, int? selectedYear)
        {
            if (string.IsNullOrEmpty(HttpContext.Session.GetString("AdminAuth")))
            {
                return RedirectToAction("Login");
            }

            try
            {
                using (var db = new SqlConnection(_conn))
                {
                  
                    await db.ExecuteAsync(@"
                        IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('UserLogin') AND name = 'MobileNumber')
                        BEGIN
                            ALTER TABLE UserLogin ADD MobileNumber NVARCHAR(20);
                        END");
                    string syncDataSql = @"
    -- 1. Ensure UserLogin can handle multiple subject names (Terminated with semicolon)
    IF EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('UserLogin') AND name = 'Subjects')
    BEGIN
        ALTER TABLE UserLogin ALTER COLUMN Subjects NVARCHAR(MAX);
    END; -- <--- This semicolon is crucial for the CTE below

    -- 2. Sync Data using CTE
    WITH SourceData AS (
        SELECT 
            TRIM(LOWER(acc.Email)) as Email, 
            acc.FullName, 
            acc.MobileNumber, 
            -- Safely split IDs and aggregate names
            (SELECT STRING_AGG(CAST(s.SubjectName AS VARCHAR(MAX)), ', ') 
             FROM [dbo].[Subjects] s 
             WHERE s.Id IN (SELECT CAST(value AS INT) FROM STRING_SPLIT(acad.SelectedSubjectIds, ','))) as CombinedSubjectNames,
            (SELECT TOP 1 SemesterName FROM [dbo].[Semesters] WHERE Id = acad.SemesterId) as SemesterName,
            acad.AcademicFilePath, 
            FORMAT(stud.DateOfBirth, 'yyyy-MM-dd') as DOB,
            stud.HallTicketNumber,
            ROW_NUMBER() OVER (PARTITION BY acc.Email ORDER BY acc.Id DESC) as RowNum
        FROM [dbo].[StudentAccounts] acc
        LEFT JOIN [dbo].[StudentAcademics] acad ON acc.Id = acad.StudentId  
        LEFT JOIN [dbo].[Students] stud ON acc.Id = stud.Id
        WHERE acc.Email != 'admin123'
    )
    MERGE INTO UserLogin AS Target
    USING (SELECT * FROM SourceData WHERE RowNum = 1) AS Source
    ON LOWER(Target.Email) = Source.Email
    WHEN MATCHED THEN
        UPDATE SET 
            Target.StudentName = Source.FullName,
            Target.MobileNumber = Source.MobileNumber,
            Target.Subjects = ISNULL(Source.CombinedSubjectNames, Target.Subjects),
            Target.Semester = ISNULL(Source.SemesterName, Target.Semester),
            Target.FilePath = ISNULL(Source.AcademicFilePath, Target.FilePath),
            Target.DOB = ISNULL(Source.DOB, Target.DOB),
            Target.HallTicket = ISNULL(Source.HallTicketNumber, Target.HallTicket)
    WHEN NOT MATCHED THEN
        INSERT (Email, StudentName, MobileNumber, Subjects, Semester, FilePath, DOB, HallTicket)
        VALUES (Source.Email, Source.FullName, Source.MobileNumber, 
                Source.CombinedSubjectNames, Source.SemesterName, Source.AcademicFilePath, Source.DOB, Source.HallTicketNumber);";
                    await db.ExecuteAsync(syncDataSql);

                  
                    int currentYear = DateTime.Now.Year;
                    ViewBag.Years = Enumerable.Range(2020, currentYear - 2020 + 1).OrderByDescending(y => y).ToList();
                    ViewBag.SelectedYear = selectedYear;
                    ViewBag.CurrentStatus = statusFilter;

                  
                    string selectSql = @"
                        SELECT 
                            ROW_NUMBER() OVER (ORDER BY UL.StudentName) AS SlNo, 
                            UL.Id, UL.StudentName, UL.Email, UL.MobileNumber, UL.Subjects, 
                            UL.Semester, UL.FilePath, UL.DOB, UL.HallTicket,
                            acc.Status
                        FROM UserLogin UL
                        INNER JOIN StudentAccounts acc ON UL.Id = acc.Id
                        WHERE UL.Email != 'admin123'";

                    if (statusFilter.HasValue)
                        selectSql += " AND acc.Status = @Status";

                    if (selectedYear.HasValue)
                        selectSql += " AND YEAR(acc.CreatedAt) = @Year";

                    var students = await db.QueryAsync<dynamic>(selectSql, new { Status = statusFilter, Year = selectedYear });

                  
                    return View("Dashboard", students);
                }
            }
            catch (Exception ex)
            {
                return Content("Error: " + ex.Message);
            }
        }

        [HttpPost]
        public async Task<IActionResult> UpdateStatus(int id, string status)
        {
            if (string.IsNullOrEmpty(HttpContext.Session.GetString("AdminAuth")))
                return Json(new { success = false, message = "Unauthorized" });

            using (var db = new SqlConnection(_conn))
            {
                byte statusValue = (byte)(status == "Accepted" ? 1 : 2);
                string sql = "UPDATE [dbo].[StudentAccounts] SET Status = @Status WHERE Id = @Id";
                await db.ExecuteAsync(sql, new { Status = statusValue, Id = id });
                return Json(new { success = true, message = $"Student {status} successfully." });
            }
        }
    }
}