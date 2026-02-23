using Dapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace StudentRegistrationApp.Controllers
{
    public class BacklogController : Controller
    {
        private readonly string _connectionString;

        public BacklogController(IConfiguration configuration)
        {
            _connectionString = configuration.GetConnectionString("DefaultConnection");
        }

        public async Task<IActionResult> Apply()
        {
            using (var db = new SqlConnection(_connectionString))
            {
                ViewBag.StudentList = await db.QueryAsync("SELECT Id, FirstName + ' ' + LastName AS FullName FROM Students");
                ViewBag.SemesterList = await db.QueryAsync("SELECT Id, SemesterName FROM Semesters");
                return View();
            }
        }

        [HttpGet]
        public async Task<JsonResult> GetSubjectsBySemester(int semesterId)
        {
            using (var db = new SqlConnection(_connectionString))
            {
                var subjects = await db.QueryAsync("SELECT Id, SubjectName, Amount FROM Subjects WHERE SemesterId = @SemId", new { SemId = semesterId });
                return Json(subjects);
            }
        }

        [HttpPost]
        public async Task<JsonResult> SubmitBacklog(int studentId, List<int> subjectIds)
        {
            try
            {
                using (var db = new SqlConnection(_connectionString))
                {
                   
                    var current = await db.QueryFirstOrDefaultAsync<string>(
                        "SELECT SelectedSubjectIds FROM StudentAcademics WHERE StudentId = @Id",
                        new { Id = studentId }) ?? "";

                  
                    var updatedSet = new HashSet<string>(current.Split(',', StringSplitOptions.RemoveEmptyEntries));
                    foreach (var id in subjectIds) updatedSet.Add(id.ToString());

                    string finalIds = string.Join(",", updatedSet);

                   
                    await db.ExecuteAsync(@"
                UPDATE StudentAcademics 
                SET SelectedSubjectIds = @Final, 
                    UpdatedAt = GETDATE() 
                WHERE StudentId = @Id",
                        new { Final = finalIds, Id = studentId });

                    return Json(new { success = true, message = "Backlog subjects added. Please proceed to payment." });
                }
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        
       }
    }
}