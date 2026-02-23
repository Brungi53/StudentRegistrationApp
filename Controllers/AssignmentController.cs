using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Dapper;
using System.IO;

namespace StudentRegistrationApp.Controllers
{
    public class AssignmentController : Controller
    {
        private readonly string _conn = @"Server=(localdb)\MSSQLLocalDB;Database=StudentRegistrationDB;Trusted_Connection=True;";
        private readonly IWebHostEnvironment _env;

        public AssignmentController(IWebHostEnvironment env) => _env = env;

        public async Task<IActionResult> AssignmentList()
        {
            try
            {
                using (var db = new SqlConnection(_conn))
                {
                    string sql = @"
                    IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Assignments')
                    BEGIN
                        CREATE TABLE Assignments (
                            Id INT PRIMARY KEY IDENTITY(1,1),
                            Title NVARCHAR(200),
                            StudentId INT,
                            FilePath NVARCHAR(MAX),
                            UploadDate DATETIME DEFAULT GETDATE()
                        )
                    END
                    ELSE IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('Assignments') AND name = 'FilePath')
                    BEGIN
                        ALTER TABLE Assignments ADD FilePath NVARCHAR(MAX);
                    END;

                    SELECT S.*, A.FilePath, A.Id as AssignmentId 
                    FROM Students S 
                    LEFT JOIN Assignments A ON S.Id = A.StudentId";

                    var result = await db.QueryAsync<dynamic>(sql);
                    return View(result);
                }
            }
            catch (Exception ex)
            {
                await LogExceptionToFile(ex);
                return View("Error"); 
            }
        }
        [HttpPost]
        public async Task<IActionResult> AssignmentUpload(int studentId, IFormFile assignmentFile)
        {
            try
            {
                if (assignmentFile != null)
                {
                   
                    string extension = Path.GetExtension(assignmentFile.FileName).ToLower();
                    string[] allowedExtensions = { ".png", ".jpg", ".jpeg", ".mpeg" };

                    if (!allowedExtensions.Contains(extension))
                    {
                       
                        throw new InvalidDataException($"Unauthorized file upload attempt: {assignmentFile.FileName}. Only PNG, JPEG, and MPEG are allowed.");
                    }

                   
                    string fileName = Guid.NewGuid() + extension;
                    string path = Path.Combine(_env.WebRootPath, "uploads/assignments", fileName);

                    if (!Directory.Exists(Path.GetDirectoryName(path)))
                        Directory.CreateDirectory(Path.GetDirectoryName(path));

                    using (var stream = new FileStream(path, FileMode.Create))
                    {
                        await assignmentFile.CopyToAsync(stream);
                    }

                    using (var db = new SqlConnection(_conn))
                    {
                        string sql = @"
                    IF EXISTS (SELECT 1 FROM Assignments WHERE StudentId = @id)
                        UPDATE Assignments SET FilePath = @path WHERE StudentId = @id
                    ELSE
                        INSERT INTO Assignments (Title, StudentId, FilePath) VALUES ('Assignment', @id, @path)";

                        await db.ExecuteAsync(sql, new { path = fileName, id = studentId });
                    }
                }
            }
            catch (Exception ex)
            {
               
                await LogExceptionToFile(ex);
            }

            return RedirectToAction(nameof(AssignmentList));
        }

        [HttpPost]
        public async Task<IActionResult> DeleteAssignment(int studentId)
        {
            try
            {
                using (var db = new SqlConnection(_conn))
                {
                    string sql = "DELETE FROM Assignments WHERE StudentId = @id";
                    await db.ExecuteAsync(sql, new { id = studentId });
                }
            }
            catch (Exception ex)
            {
                await LogExceptionToFile(ex);
            }
            return RedirectToAction(nameof(AssignmentList));
        }

        
        private async Task LogExceptionToFile(Exception ex)
        {
            try
            {
                
                string logDirectory = Path.Combine(_env.WebRootPath, "EXCEPTION");
                if (!Directory.Exists(logDirectory))
                    Directory.CreateDirectory(logDirectory);

               
                string fileName = $"Log_{DateTime.Now:yyyy-MM-dd}.txt";
                string filePath = Path.Combine(logDirectory, fileName);

                
                string logContent = $@"
-----------------------------------------------------------
Timestamp: {DateTime.Now}
Message  : {ex.Message}
StackTrace: {ex.StackTrace}
-----------------------------------------------------------
";
                // Append text to file
                await System.IO.File.AppendAllTextAsync(filePath, logContent);
            }
            catch
            {
               
            }
        }
    }
}