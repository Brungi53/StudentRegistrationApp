using Dapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using System.Drawing;

public class ExamController : Controller
{
    private readonly string _connectionString;

    public ExamController(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("DefaultConnection");
    }
    public async Task<IActionResult> Apply(int id)
    {
        using (var db = new SqlConnection(_connectionString))
        {
            // 1. Fetch the specific student's academic record including the Marks string
            var record = await db.QueryFirstOrDefaultAsync<dynamic>(
                "SELECT SelectedSubjectIds, PaidSubjectIds, Marks FROM StudentAcademics WHERE StudentId = @Id",
                new { Id = id });

            if (record != null)
            {
                // 2. Fetch details for each selected subject
                string sql = @"
            SELECT  
                s.Id, s.SubjectName, s.Amount, sem.SemesterName,
                CASE 
                    WHEN CHARINDEX(',' + CAST(s.Id AS VARCHAR) + ',', ',' + ISNULL(@Paid, '') + ',') > 0 THEN 1 
                    ELSE 2 
                END AS [Status] 
            FROM Subjects s
            LEFT JOIN Semesters sem ON s.SemesterId = sem.Id
            WHERE s.Id IN (SELECT value FROM STRING_SPLIT(@Selected, ','))
            ORDER BY sem.Id, s.SubjectName";

                var subjects = (await db.QueryAsync<dynamic>(sql, new
                {
                    Selected = (string)record.SelectedSubjectIds,
                    Paid = (string)record.PaidSubjectIds
                })).ToList();

                // 3. Populate ViewBags for the View
                ViewBag.SubjectList = subjects;
                ViewBag.TotalAmount = subjects.Where(x => x.Status == 2).Sum(x => (decimal)x.Amount);

                // Collect only unpaid IDs to send to the 'ConfirmApplication' method later
                ViewBag.UnpaidIds = string.Join(",", subjects.Where(x => x.Status == 2).Select(x => x.Id));

                // Optional: Pass the raw marks string if you want to split it in the View
                ViewBag.RawMarks = record.Marks;
            }

            ViewBag.SelectedStudentId = id;

            // Fetching the student list for the dropdown
            ViewBag.StudentList = await db.QueryAsync<dynamic>(
                "SELECT Id, StudentName as FullName FROM UserLogin"); // Adjusting table name to UserLogin based on your previous code

            return View();
        }
    }
    [HttpPost]
    public async Task<IActionResult> AddNewSubject(int studentId, string newSubjectIds)
    {
        using (var db = new SqlConnection(_connectionString))
        {

            string sql = @"
                UPDATE StudentAcademics 
                SET SelectedSubjectIds = CASE 
                        WHEN SelectedSubjectIds IS NULL OR SelectedSubjectIds = '' THEN @NewIds 
                        WHEN CHARINDEX(',' + @NewIds + ',', ',' + SelectedSubjectIds + ',') > 0 THEN SelectedSubjectIds
                        ELSE SelectedSubjectIds + ',' + @NewIds 
                    END,
                    UpdatedAt = GETDATE()
                WHERE StudentId = @SId";

            await db.ExecuteAsync(sql, new { NewIds = newSubjectIds, SId = studentId });
        }
        return RedirectToAction("Apply", new { id = studentId });
    }

    [HttpPost]
    public async Task<JsonResult> ConfirmApplication(decimal totalAmount, int studentId, string newPaidIds)
    {
        using (var db = new SqlConnection(_connectionString))
        {
            await db.OpenAsync();
            using (var transaction = db.BeginTransaction())
            {
                try
                {
                    // 1. Get current paid string for THIS student
                    var current = await db.QueryFirstOrDefaultAsync<string>(
                        "SELECT PaidSubjectIds FROM StudentAcademics WHERE StudentId = @Id",
                        new { Id = studentId }, transaction) ?? "";

                    // 2. Add new IDs to the string
                    var paidSet = new HashSet<string>(current.Split(',', StringSplitOptions.RemoveEmptyEntries));
                    foreach (var id in newPaidIds.Split(',')) paidSet.Add(id.Trim());
                    string merged = string.Join(",", paidSet);

                    // 3. Update the student record
                    await db.ExecuteAsync(@"
                    UPDATE StudentAcademics 
                    SET PaidSubjectIds = @Merged, 
                        TotalExamAmount = ISNULL(TotalExamAmount, 0) + @Total,
                        UpdatedAt = GETDATE()
                    WHERE StudentId = @Id",
                        new { Merged = merged, Total = totalAmount, Id = studentId }, transaction);

                    transaction.Commit();
                    return Json(new { success = true });
                }
                catch (Exception ex)
                {
                    transaction.Rollback();
                    return Json(new { success = false, message = ex.Message });
                }
            }
        }
    }
}







        