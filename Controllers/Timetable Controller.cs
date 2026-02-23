using Dapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using StudentRegistrationApp.Controllers;

public class TimetableController : AdminBaseController
{
    private readonly string _connectionString;

    public TimetableController(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("DefaultConnection");
    }


    public async Task<IActionResult> Generate()
    {
        // Add this line to hide the dropdown on this page
        ViewData["HideAdminMenu"] = true;

        if (!IsAdminAuthenticated()) return RedirectToAction("Login", "Admin");

        if (string.IsNullOrEmpty(_connectionString))
            return Content("Error: Connection string not found.");

        using (var db = new SqlConnection(_connectionString))
        {
            ViewBag.Semesters = await db.QueryAsync<dynamic>("SELECT Id FROM Semesters");
            return View();
        }
    
}
    [HttpGet]
    public async Task<JsonResult> GetGeneratedSchedule(int semesterId)
    {
        using (var db = new SqlConnection(_connectionString))
        {
           
            var sql = @"SELECT 
                        es.ExamDate AS ExamDate, 
                        ts.SlotDisplay AS SlotDisplay, 
                        s.SubjectName AS SubjectName 
                    FROM ExamSchedules es
                    JOIN TimeSlots ts ON es.SlotId = ts.Id
                    JOIN Subjects s ON es.SubjectId = s.Id
                    WHERE es.SemesterId = @sid
                    ORDER BY es.ExamDate ASC, ts.Id ASC";

            var results = await db.QueryAsync<dynamic>(sql, new { sid = semesterId });
            return Json(results);
        }
    }

    [HttpGet]
    public async Task<JsonResult> GetSubjectsBySemester(int semesterId)
    {
        using (var db = new SqlConnection(_connectionString))
        {
            var subjects = await db.QueryAsync<dynamic>(
                "SELECT Id, SubjectName FROM Subjects WHERE SemesterId = @semId",
                new { semId = semesterId });
            return Json(subjects);
        }
    }


    [HttpPost]
    public async Task<JsonResult> SaveSchedule(int semesterId, DateTime startDate)
    {
        using (var db = new SqlConnection(_connectionString))
        {
            await db.OpenAsync();
            using (var transaction = db.BeginTransaction())
            {
                try
                {
                   
                    var subjects = (await db.QueryAsync<int>(
                        "SELECT Id FROM Subjects WHERE SemesterId = @sid",
                        new { sid = semesterId }, transaction)).ToList();

                    if (!subjects.Any())
                        return Json(new { success = false, message = "No subjects found for this semester." });

             
                    var slots = (await db.QueryAsync<dynamic>(
                        "SELECT Id FROM TimeSlots ORDER BY Id", null, transaction)).ToList();

                    if (slots.Count < 2)
                        return Json(new { success = false, message = "System requires at least 2 time slots defined." });

              
                    int daysNeeded = (int)Math.Ceiling(subjects.Count / 2.0);
                    DateTime endDate = startDate.AddDays(daysNeeded - 1);

                    var conflictExists = await db.ExecuteScalarAsync<bool>(
                        @"SELECT CASE WHEN EXISTS (
                        SELECT 1 FROM ExamSchedules 
                        WHERE SemesterId <> @sid 
                        AND ExamDate BETWEEN @start AND @end
                    ) THEN 1 ELSE 0 END",
                        new { sid = semesterId, start = startDate, end = endDate }, transaction);

                    if (conflictExists)
                        return Json(new { success = false, message = "Conflict: Another semester already has exams scheduled during this date range." });

                   
                    await db.ExecuteAsync("DELETE FROM ExamSchedules WHERE SemesterId = @sid",
                        new { sid = semesterId }, transaction);

                   
                    DateTime currentDay = startDate;
                    int subjectsToday = 0;

                    foreach (var subId in subjects)
                    {
                        if (subjectsToday >= 2)
                        {
                            currentDay = currentDay.AddDays(1);
                            subjectsToday = 0;
                        }

                        var slotId = slots[subjectsToday].Id;

                        await db.ExecuteAsync(
                            @"INSERT INTO ExamSchedules (SemesterId, SubjectId, ExamDate, SlotId) 
                          VALUES (@sem, @sub, @date, @slot)",
                            new { sem = semesterId, sub = subId, date = currentDay.Date, slot = slotId },
                            transaction
                        );

                        subjectsToday++;
                    }

                    transaction.Commit();
                    return Json(new { success = true });
                }
                catch (Exception ex)
                {
                    transaction.Rollback();
                    return Json(new { success = false, message = "Error: " + ex.Message });
                }
            }
        }
    }

    public async Task<IActionResult> Preview(int semesterId)
    {
        using (var db = new SqlConnection(_connectionString))
        {
            var sql = @"SELECT es.ExamDate, s.SubjectName, ts.SlotDisplay 
                    FROM ExamSchedules es
                    JOIN Subjects s ON es.SubjectId = s.Id
                    JOIN TimeSlots ts ON es.SlotId = ts.Id
                    WHERE es.SemesterId = @sid
                    ORDER BY es.ExamDate, ts.Id";

            var schedule = await db.QueryAsync<dynamic>(sql, new { sid = semesterId });
            return PartialView("_TimetableTable", schedule);
        }
    }


    public IActionResult DownloadPdf(string htmlContent)
    {
        var converter = new SelectPdf.HtmlToPdf();
        var doc = converter.ConvertHtmlString(htmlContent);
        byte[] pdf = doc.Save();
        doc.Close();
        return File(pdf, "application/pdf", "Exam_Timetable.pdf");
    }

    [HttpPost]
    public async Task<JsonResult> GenerateFinalTable()
    {
        using (var db = new SqlConnection(_connectionString))
        {
            
            string createTableSql = @"
            IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'GenerateTimetable')
            BEGIN
                CREATE TABLE GenerateTimetable (
                    Id INT PRIMARY KEY IDENTITY(1,1),
                    ExamDate DATE,
                    SubjectId INT,
                    SlotId INT,
                    SemesterId INT
                );
            END";

            await db.ExecuteAsync(createTableSql);

        
            string insertSql = @"
            TRUNCATE TABLE GenerateTimetable;

            INSERT INTO GenerateTimetable (ExamDate, SubjectId, SlotId, SemesterId)
            SELECT es.ExamDate, es.SubjectId, es.SlotId, es.SemesterId
            FROM ExamTimetable es
            ORDER BY es.ExamDate, es.SlotId;";

            try
            {
                await db.ExecuteAsync(insertSql);
                return Json(new { success = true, message = "Table generated successfully with raw IDs." });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }
    
}
}