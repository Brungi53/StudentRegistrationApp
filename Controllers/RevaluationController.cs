using Dapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using System.Data;

namespace StudentRegistrationApp.Controllers
{
    public class RevaluationController : Controller
    {
        private readonly string _connectionString;

        public RevaluationController(IConfiguration configuration)
        {
            _connectionString = configuration.GetConnectionString("DefaultConnection");
        }

        public IActionResult Index()
        {
            return View();
        }

        [HttpGet]
        public async Task<IActionResult> GetStudentMarks(string hallTicket)
        {
            if (string.IsNullOrEmpty(hallTicket)) return Json(new List<object>());

            using (var db = new SqlConnection(_connectionString))
            {
                string sql = @"
                    SELECT s.Marks, 
                    (SELECT STRING_AGG(sub.SubjectName, ',') 
                     FROM Subjects sub 
                     WHERE sub.Id IN (SELECT value FROM STRING_SPLIT(CAST(s.SelectedSubjectIds AS VARCHAR(MAX)), ','))) AS Subjects
                    FROM StudentAcademics s
                    INNER JOIN UserLogin u ON s.StudentId = u.Id
                    WHERE u.HallTicket = @HT";

                var rawData = await db.QueryFirstOrDefaultAsync<dynamic>(sql, new { HT = hallTicket.Trim() });

                if (rawData == null) return Json(new List<object>());

                string[] subjects = rawData.Subjects?.ToString().Split(',') ?? new string[0];
                string[] marks = rawData.Marks?.ToString().Split(',') ?? new string[0];

                var resultList = new List<object>();
                for (int i = 0; i < subjects.Length; i++)
                {
                    resultList.Add(new
                    {
                        subjectName = subjects[i].Trim(),
                        markValue = (marks.Length > i) ? marks[i].Trim() : "0"
                    });
                }

                return Json(resultList);
            }
        }

        [HttpPost]
        public async Task<IActionResult> SubmitApplication([FromBody] RevaluationSubmission model)
        {
            using (var db = new SqlConnection(_connectionString))
            {
                await db.OpenAsync();

                var student = await db.QueryFirstOrDefaultAsync<dynamic>(
                    "SELECT Id FROM UserLogin WHERE HallTicket = @HT", new { HT = model.HallTicket });

                if (student == null) return BadRequest("Student not found.");

                using (var trans = db.BeginTransaction())
                {
                    try
                    {
                        string sql = @"INSERT INTO RevaluationApplications 
                             (StudentId, HallTicket, SubjectName, CurrentMarks, ExpectedMarks, DocumentPath, PaidAmount, Status, CreatedAt) 
                             VALUES (@Sid, @HT, @Sub, @CM, @EM, @Doc, @Amt, 'Pending', GETDATE())";

                        foreach (var item in model.SelectedSubjects)
                        {
                            await db.ExecuteAsync(sql, new
                            {
                                Sid = student.Id,
                                HT = model.HallTicket,
                                Sub = item.SubjectName,
                                CM = item.CurrentMarks,
                                EM = item.ExpectedMarks,
                                Doc = model.DocumentPath ?? "NoPath",
                                Amt = 500.00m
                            }, trans);
                        }
                        trans.Commit();
                        return Ok(new { success = true });
                    }
                    catch (Exception ex)
                    {
                        trans.Rollback();
                        return StatusCode(500, ex.Message);
                    }
                }
            }
        }

        public async Task<IActionResult> AdminIndex()
        {
            using (var db = new SqlConnection(_connectionString))
            {
                string sql = "SELECT * FROM RevaluationApplications ORDER BY CreatedAt DESC";
                var list = await db.QueryAsync<dynamic>(sql);
                return View(list);
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<JsonResult> UpdateStatus(int id, string status)
        {
            using (var db = new SqlConnection(_connectionString))
            {
                await db.OpenAsync();
                using (var trans = db.BeginTransaction())
                {
                    try
                    {
                        // ✅ FIX: Check for "Accepted" (what the admin view sends)
                        if (status == "Accepted")
                        {
                            // Step 1: Get application data — StudentId, ExpectedMarks, SubjectId
                            var appData = await db.QueryFirstOrDefaultAsync<dynamic>(@"
                                SELECT ra.StudentId, ra.ExpectedMarks, s.Id as SubjectId
                                FROM RevaluationApplications ra
                                JOIN Subjects s ON ra.SubjectName = s.SubjectName
                                WHERE ra.Id = @Id", new { Id = id }, trans);

                            if (appData == null)
                            {
                                trans.Rollback();
                                return Json(new { success = false, message = "Revaluation application not found." });
                            }

                            // Step 2: Get the student's academic record
                            var academics = await db.QueryFirstOrDefaultAsync<dynamic>(
                                "SELECT Id, Marks, SelectedSubjectIds FROM StudentAcademics WHERE StudentId = @Sid",
                                new { Sid = appData.StudentId }, trans);

                            if (academics == null)
                            {
                                trans.Rollback();
                                return Json(new { success = false, message = "Student academic record not found." });
                            }

                            string[] subIdArray = ((string)academics.SelectedSubjectIds.ToString())
                                   .Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);

                            string[] marksArray = ((string)academics.Marks.ToString())
                                                           .Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);

                            // Trim each element manually
                            for (int i = 0; i < subIdArray.Length; i++) subIdArray[i] = subIdArray[i].Trim();
                            for (int i = 0; i < marksArray.Length; i++) marksArray[i] = marksArray[i].Trim();
                            // Step 4: Find which position this subject is at
                            string targetSubjectId = appData.SubjectId.ToString().Trim();
                            int index = Array.IndexOf(subIdArray, targetSubjectId);

                            if (index == -1 || index >= marksArray.Length)
                            {
                                trans.Rollback();
                                return Json(new { success = false, message = "Subject not found in student's academic record. Check SubjectId mapping." });
                            }

                            // Step 5: Replace only that subject's mark
                            marksArray[index] = appData.ExpectedMarks.ToString();
                            string newMarksString = string.Join(",", marksArray);

                            // Step 6: Save updated marks back to StudentAcademics
                            await db.ExecuteAsync(@"
                                UPDATE StudentAcademics 
                                SET Marks = @M, UpdatedAt = GETDATE() 
                                WHERE Id = @AcId",
                                new { M = newMarksString, AcId = academics.Id }, trans);

                            // Step 7: Update application status to 'Marks Updated'
                            await db.ExecuteAsync(
                                "UPDATE RevaluationApplications SET Status = 'Marks Updated' WHERE Id = @Id",
                                new { Id = id }, trans);
                        }
                        else if (status == "Rejected")
                        {
                            // Simply update status to Rejected, no marks change
                            await db.ExecuteAsync(
                                "UPDATE RevaluationApplications SET Status = @Status WHERE Id = @Id",
                                new { Status = status, Id = id }, trans);
                        }
                        else
                        {
                            trans.Rollback();
                            return Json(new { success = false, message = "Invalid status value received: " + status });
                        }

                        trans.Commit();
                        return Json(new { success = true, message = "Status updated successfully!" });
                    }
                    catch (Exception ex)
                    {
                        trans.Rollback();
                        return Json(new { success = false, message = "Error: " + ex.Message });
                    }
                }
            }
        }

        public IActionResult CheckStatus()
        {
            return View();
        }

        [HttpGet]
        public async Task<IActionResult> GetApplicationStatus(string hallTicket)
        {
            using (var db = new SqlConnection(_connectionString))
            {
                string sql = @"SELECT SubjectName, ExpectedMarks, Status, CreatedAt 
                       FROM RevaluationApplications 
                       WHERE HallTicket = @HT 
                       ORDER BY CreatedAt DESC";

                var results = await db.QueryAsync<dynamic>(sql, new { HT = hallTicket.Trim() });
                return Json(results);
            }
        }

        [HttpGet]
        public IActionResult ViewDocument(string path)
        {
            if (string.IsNullOrEmpty(path)) return BadRequest("No path provided.");

            var decodedPath = System.Net.WebUtility.UrlDecode(path);

            if (!System.IO.File.Exists(decodedPath))
                return NotFound("The file does not exist on the server path: " + decodedPath);

            var provider = new Microsoft.AspNetCore.StaticFiles.FileExtensionContentTypeProvider();
            if (!provider.TryGetContentType(decodedPath, out var contentType))
                contentType = "application/octet-stream";

            return PhysicalFile(decodedPath, contentType);
        }

        // ─── Models ───────────────────────────────────────────────────────────────

        public class RevaluationSubmission
        {
            public string HallTicket { get; set; }
            public string DocumentPath { get; set; }
            public List<SelectedSubjectDetail> SelectedSubjects { get; set; }
        }

        public class SelectedSubjectDetail
        {
            public string SubjectName { get; set; }
            public string CurrentMarks { get; set; }
            public int ExpectedMarks { get; set; }
        }
    }
}