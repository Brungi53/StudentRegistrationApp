using Dapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Data.SqlClient;
using System.Text;

namespace StudentRegistrationApp.Controllers
{
    public class HallTicketController : Controller
    {
        private readonly string _connectionString;

        public HallTicketController(IConfiguration configuration)
        {
            _connectionString = configuration.GetConnectionString("DefaultConnection");
        }

        public async Task<IActionResult> Index()
        {
            using (var db = new SqlConnection(_connectionString))
            {
                string sql = @"SELECT S.Email, S.FirstName + ' ' + S.LastName AS FullName 
                               FROM Students S
                               JOIN StudentAccounts A ON S.Email = A.Email
                               WHERE A.Status = 1";

                var students = await db.QueryAsync<dynamic>(sql);

                ViewBag.StudentList = students.Select(x => new SelectListItem
                {
                    Text = x.FullName,
                    Value = x.Email
                }).ToList();

                return View();
            }
        }

        [HttpGet]
        public async Task<JsonResult> CheckStatus(string email)
        {
            using (var db = new SqlConnection(_connectionString))
            {
                string sql = @"
                    SELECT SA.SelectedSubjectIds, SA.PaidSubjectIds, S.Id as StudentId,
                    (SELECT COUNT(*) FROM Attendances WHERE StudentRegistrationModelId = S.Id AND (MONTH(Date) = 1 OR MONTH(Date) = 2)) as DaysPresent
                    FROM StudentAcademics SA
                    INNER JOIN Students S ON S.Id = SA.StudentId
                    WHERE S.Email = @Email";

                var record = await db.QueryFirstOrDefaultAsync<dynamic>(sql, new { Email = email });

                if (record == null)
                    return Json(new { allowed = false, message = "No academic record found." });

                // 1. Check Fees
                string selected = record.SelectedSubjectIds ?? "";
                string paid = record.PaidSubjectIds ?? "";
                var selectedList = selected.Split(',', StringSplitOptions.RemoveEmptyEntries).ToList();
                var paidList = paid.Split(',', StringSplitOptions.RemoveEmptyEntries).ToList();

                if (selectedList.Any(id => !paidList.Contains(id)))
                {
                    return Json(new { allowed = false, message = "Fee Unpaid! Please complete payment for all subjects." });
                }

                // 2. Check Attendance
                double totalWorkDays = 35.00;
                double percentage = ((double)record.DaysPresent / totalWorkDays) * 100;

                if (percentage < 75)
                {
                    return Json(new
                    {
                        allowed = false,
                        message = $"Your attendance is too low ({percentage:0}%). Minimum 75% required."
                    });
                }

                return Json(new { allowed = true });
            }
        }

        [HttpPost]
        public async Task<IActionResult> GenerateTicket(string studentEmail)
        {
            if (string.IsNullOrEmpty(studentEmail)) return RedirectToAction("Index");

            using (var db = new SqlConnection(_connectionString))
            {
                
                string checkSql = @"
                    SELECT S.Id, SA.PaidSubjectIds,
                    (SELECT COUNT(*) FROM Attendances WHERE StudentRegistrationModelId = S.Id AND (MONTH(Date) = 1 OR MONTH(Date) = 2)) as DaysPresent
                    FROM Students S 
                    LEFT JOIN StudentAcademics SA ON S.Id = SA.StudentId
                    WHERE S.Email = @Email";

                var studentInfo = await db.QueryFirstOrDefaultAsync<dynamic>(checkSql, new { Email = studentEmail });

                if (studentInfo == null)
                {
                    TempData["ErrorMessage"] = "Student record not found.";
                    return RedirectToAction("Index");
                }

                double percentage = ((double)studentInfo.DaysPresent / 35) * 100;
                if (percentage < 75)
                {
                    TempData["ErrorMessage"] = $"Attendance too low ({percentage:0}%). Eligibility criteria not met.";
                    return RedirectToAction("Index");
                }

                string paidIds = studentInfo.PaidSubjectIds ?? "";

                if (string.IsNullOrEmpty(paidIds))
                {
                    TempData["ErrorMessage"] = "No paid subjects found.";
                    return RedirectToAction("Index");
                }
               
                string sql = @"
                    SELECT 
                        S.FirstName, S.LastName, S.DateOfBirth, 
                        U.HallTicket, 
                        Sem.SemesterName AS SubjectSemester, 
                        Sub.SubjectName, 
                        TS.SlotDisplay,
                        ES.ExamDate
                    FROM Students S
                    INNER JOIN UserLogin U ON S.Email = U.Email
                    INNER JOIN ExamSchedules ES ON ES.SubjectId IN (SELECT value FROM STRING_SPLIT(@Paid, ','))
                    INNER JOIN Subjects Sub ON ES.SubjectId = Sub.Id
                    INNER JOIN TimeSlots TS ON ES.SlotId = TS.Id
                    INNER JOIN Semesters Sem ON ES.SemesterId = Sem.Id 
                    WHERE S.Email = @Email 
                    ORDER BY ES.ExamDate ASC";

                var paidResults = (await db.QueryAsync<dynamic>(sql, new { Email = studentEmail, Paid = paidIds })).ToList();

                if (!paidResults.Any())
                {
                    TempData["ErrorMessage"] = "No confirmed exam dates found for your paid subjects.";
                    return RedirectToAction("Index");
                }

                return GeneratePdfFromHtml(paidResults);
            }
        }

        private IActionResult GeneratePdfFromHtml(List<dynamic> results)
        {
            var student = results.First();
            StringBuilder sb = new StringBuilder();

            sb.Append("<html><head><style>");
            sb.Append("body { font-family: 'Arial', sans-serif; padding: 10px; }");
            sb.Append(".ticket-container { border: 4px double #000; padding: 25px; width: 800px; margin: auto; }");
            sb.Append("table { width: 100%; border-collapse: collapse; margin-top: 15px; }");
            sb.Append("th, td { border: 1px solid #333; padding: 10px; text-align: center; }");
            sb.Append("th { background-color: #f4f4f4; }");
            sb.Append(".student-info { margin-bottom: 20px; line-height: 1.6; }");
            sb.Append("@media print { .no-print { display: none; } }");
            sb.Append("</style></head><body>");

            sb.Append("<div class='ticket-container'>");
            sb.Append("<h2 style='text-align:center; text-decoration: underline;'>EXAMINATION HALL TICKET</h2>");

            sb.Append("<div class='student-info'>");
            sb.Append($"<b>Name:</b> {student.FirstName} {student.LastName}<br/>");
            sb.Append($"<b>Hall Ticket No:</b> {student.HallTicket}<br/>");
            sb.Append($"<b>Date of Birth:</b> {student.DateOfBirth:dd-MMM-yyyy}");
            sb.Append("</div>");

            sb.Append("<table><thead><tr>");
            sb.Append("<th>Exam Date</th>");
            sb.Append("<th>Sem</th>");
            sb.Append("<th>Subject Name</th>");
            sb.Append("<th>Time Slot</th>");
            sb.Append("</tr></thead><tbody>");

            foreach (var row in results)
            {
                sb.Append("<tr>");
                sb.Append($"<td>{row.ExamDate:dd-MMM-yyyy}</td>");
                sb.Append($"<td>{row.SubjectSemester}</td>");
                sb.Append($"<td style='text-align:left;'>{row.SubjectName}</td>");
                sb.Append($"<td>{row.SlotDisplay}</td>");
                sb.Append("</tr>");
            }

            sb.Append("</tbody></table>");
            sb.Append("<div style='margin-top:80px; display:flex; justify-content:space-between;'>");
            sb.Append("<div style='text-align:center;'>_________________<br/>Student's Signature</div>");
            sb.Append("<div style='text-align:center;'>_________________<br/>Controller of Examinations</div>");
            sb.Append("</div></div>");

            sb.Append("<div style='text-align:center; margin-top:20px;' class='no-print'>");
            sb.Append("<button onclick='window.print()' style='padding:10px 25px; background-color:#2c3e50; color:white; border:none; border-radius:4px; cursor:pointer;'>Download PDF</button>");
            sb.Append("</div>");

            sb.Append("</body></html>");

            return Content(sb.ToString(), "text/html");
        }
    }
}