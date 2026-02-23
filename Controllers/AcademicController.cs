using Dapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using StudentRegistrationApp.Models;
using System.Data;

namespace StudentRegistrationApp.Controllers
{
    public class AcademicController : Controller
    {
        private readonly string _conn;
        private readonly IWebHostEnvironment _hostEnvironment;

        public AcademicController(IConfiguration configuration, IWebHostEnvironment hostEnvironment)
        {
            _conn = configuration.GetConnectionString("DefaultConnection");
            _hostEnvironment = hostEnvironment;
        }

        // ==========================================
        // 1. SEMESTER MANAGEMENT
        // ==========================================

        public async Task<IActionResult> Semester()
        {
            using (var db = new SqlConnection(_conn))
            {
                var semesters = await db.QueryAsync<Semester>("SELECT Id, SemesterName FROM Semesters");
                return View(semesters);
            }
        }

        [HttpPost]
        public async Task<IActionResult> AddSemester(string SemesterName)
        {
            if (string.IsNullOrWhiteSpace(SemesterName))
            {
                TempData["Error"] = "Semester name cannot be empty.";
                return RedirectToAction("Semester");
            }

            using (var db = new SqlConnection(_conn))
            {
                string checkSql = "SELECT COUNT(1) FROM Semesters WHERE LOWER(SemesterName) = LOWER(@Name)";
                int count = await db.ExecuteScalarAsync<int>(checkSql, new { Name = SemesterName.Trim() });

                if (count > 0) TempData["Error"] = "This semester name already exists!";
                else
                {
                    await db.ExecuteAsync("INSERT INTO Semesters (SemesterName) VALUES (@Name)", new { Name = SemesterName.Trim() });
                    TempData["Success"] = "Semester added successfully.";
                }
            }
            return RedirectToAction("Semester");
        }

        [HttpPost]
        public async Task<IActionResult> EditSemester(int Id, string SemesterName)
        {
            if (string.IsNullOrWhiteSpace(SemesterName))
            {
                TempData["Error"] = "Semester name cannot be empty.";
                return RedirectToAction("Semester");
            }

            using (var db = new SqlConnection(_conn))
            {
                string checkSql = "SELECT COUNT(1) FROM Semesters WHERE LOWER(SemesterName) = LOWER(@Name) AND Id != @Id";
                int count = await db.ExecuteScalarAsync<int>(checkSql, new { Name = SemesterName.Trim(), Id });

                if (count > 0) TempData["Error"] = "Semester name already exists.";
                else
                {
                    await db.ExecuteAsync("UPDATE Semesters SET SemesterName = @Name WHERE Id = @Id", new { Name = SemesterName.Trim(), Id });
                    TempData["Success"] = "Updated successfully.";
                }
            }
            return RedirectToAction("Semester");
        }

        public async Task<IActionResult> DeleteSemester(int id)
        {
            using (var db = new SqlConnection(_conn))
            {
                await db.ExecuteAsync("DELETE FROM Semesters WHERE Id = @id", new { id });
            }
            return RedirectToAction("Semester");
        }

        // ==========================================
        // 2. SUBJECTS MANAGEMENT
        // ==========================================

        public async Task<IActionResult> Subjects()
        {
            await EnsureTablesExist();
            using (var db = new SqlConnection(_conn))
            {
                // Use dynamic to avoid needing a Subject Model with a SemesterName property
                string sql = @"SELECT sub.*, sem.SemesterName 
                        FROM Subjects sub 
                        LEFT JOIN Semesters sem ON sub.SemesterId = sem.Id";

                var data = await db.QueryAsync<dynamic>(sql);

                // Fetch semesters for the dropdown list
                ViewBag.Semesters = (await db.QueryAsync<dynamic>("SELECT Id, SemesterName FROM Semesters")).ToList();

                return View(data);
            }
        }

        [HttpPost]
        public async Task<IActionResult> AddSubject(string SubjectName, int SemesterId)
        {
            if (string.IsNullOrWhiteSpace(SubjectName) || SemesterId <= 0)
            {
                TempData["Error"] = "Subject name and Semester are required.";
                return RedirectToAction("Subjects");
            }

            using (var db = new SqlConnection(_conn))
            {
                string checkSql = "SELECT COUNT(1) FROM Subjects WHERE LOWER(SubjectName) = LOWER(@Name) AND SemesterId = @SemId";
                int count = await db.ExecuteScalarAsync<int>(checkSql, new { Name = SubjectName.Trim(), SemId = SemesterId });

                if (count > 0) TempData["Error"] = "This subject already exists in this semester!";
                else
                {
                    await db.ExecuteAsync("INSERT INTO Subjects (SubjectName, SemesterId) VALUES (@Name, @SemId)",
                        new { Name = SubjectName.Trim(), SemId = SemesterId });
                    TempData["Success"] = "Subject added successfully.";
                }
            }
            return RedirectToAction("Subjects");
        }

        [HttpPost]
        public async Task<IActionResult> EditSubject(int Id, string SubjectName, int SemesterId)
        {
            if (string.IsNullOrWhiteSpace(SubjectName))
            {
                TempData["Error"] = "Subject name cannot be empty.";
                return RedirectToAction("Subjects");
            }

            using (var db = new SqlConnection(_conn))
            {
                string checkSql = "SELECT COUNT(1) FROM Subjects WHERE LOWER(SubjectName) = LOWER(@Name) AND Id != @Id AND SemesterId = @SemId";
                int count = await db.ExecuteScalarAsync<int>(checkSql, new { Name = SubjectName.Trim(), Id, SemId = SemesterId });

                if (count > 0) TempData["Error"] = "Subject already exists in this semester.";
                else
                {
                    await db.ExecuteAsync("UPDATE Subjects SET SubjectName = @Name, SemesterId = @SemId WHERE Id = @Id",
                        new { Name = SubjectName.Trim(), SemId = SemesterId, Id });
                    TempData["Success"] = "Updated successfully.";
                }
            }
            return RedirectToAction("Subjects");
        }

        public async Task<IActionResult> DeleteSubject(int id)
        {
            using (var db = new SqlConnection(_conn))
            {
                await db.ExecuteAsync("DELETE FROM Subjects WHERE Id = @Id", new { Id = id });
            }
            return RedirectToAction("Subjects");
        }

        // ==========================================
        // 3. STUDENT ACADEMIC LOGIC
        // ==========================================

        [HttpGet]
        public async Task<IActionResult> StudentAcademic()
        {
            using (var db = new SqlConnection(_conn))
            {
                ViewBag.AllStudents = (await db.QueryAsync("SELECT Id, FirstName, LastName FROM Students")).ToList();

                // CHANGE THIS: Remove <Subject> and use QueryAsync<dynamic>
                ViewBag.SubjectList = (await db.QueryAsync<dynamic>("SELECT Id, SubjectName, SemesterId FROM Subjects")).ToList();

                ViewBag.Semesters = (await db.QueryAsync("SELECT Id, SemesterName AS Name FROM Semesters")).ToList();
            }
            return View();
        }
        [HttpGet]
        public async Task<IActionResult> GetStudentDetails(int id)
        {
            using (var db = new SqlConnection(_conn))
            {
                // Returns raw string data to prevent conversion errors in the view model binder
                string sql = "SELECT * FROM StudentAcademics WHERE StudentId = @id";
                var records = await db.QueryAsync(sql, new { id });
                return Json(records);
            }
        }

        [HttpPost]
        public async Task<IActionResult> SaveAcademicRecords()
        {
            return await HandleAcademicTransaction();
        }

        [HttpPost]
        public async Task<IActionResult> UpdateAcademicRecords()
        {
            return await HandleAcademicTransaction();
        }

        private async Task<IActionResult> HandleAcademicTransaction()
        {
            if (!int.TryParse(Request.Form["StudentId"], out int studentId))
                return Json(new { success = false, message = "Invalid Student ID" });

            try
            {
                using (var db = new SqlConnection(_conn))
                {
                    await db.OpenAsync();
                    using (var trans = db.BeginTransaction())
                    {
                        // 1. Preserve existing data (Files & Paid status)
                        var existingData = (await db.QueryAsync<dynamic>(
                            "SELECT SemesterId, AcademicFilePath, PaidSubjectIds FROM StudentAcademics WHERE StudentId = @Id",
                            new { Id = studentId }, trans)).ToList();

                        string preservedPaidIds = existingData.FirstOrDefault(x => !string.IsNullOrEmpty(x.PaidSubjectIds))?.PaidSubjectIds ?? "";


                        await db.ExecuteAsync("DELETE FROM StudentAcademics WHERE StudentId = @Id", new { Id = studentId }, trans);


                        var semesterKeys = Request.Form.Keys.Where(k => k.EndsWith(".SemesterId")).ToList();

                        for (int i = 0; i < semesterKeys.Count; i++)
                        {
                            string semId = Request.Form[$"Records[{i}].SemesterId"];
                            string course = Request.Form[$"Records[{i}].Course"];
                            string remarks = Request.Form[$"Records[{i}].Remarks"];


                            var selectedSubs = Request.Form[$"Records[{i}].SelectedSubjectIds"];
                            string subjectIdsString = string.Join(",", selectedSubs);


                            var file = Request.Form.Files.GetFile($"Records[{i}].AcademicFile");
                            string fileName = existingData.FirstOrDefault(x => x.SemesterId.ToString() == semId)?.AcademicFilePath ?? "";

                            if (file != null && file.Length > 0)
                            {
                                string folder = Path.Combine(_hostEnvironment.WebRootPath, "uploads/academics");
                                if (!Directory.Exists(folder)) Directory.CreateDirectory(folder);

                                fileName = Guid.NewGuid().ToString() + "_" + Path.GetFileName(file.FileName);
                                using (var stream = new FileStream(Path.Combine(folder, fileName), FileMode.Create))
                                {
                                    await file.CopyToAsync(stream);
                                }
                            }


                            string insertSql = @"INSERT INTO StudentAcademics 
                                (StudentId, SemesterId, CourseDescription, AcademicRemarks, AcademicFilePath, SelectedSubjectIds, PaidSubjectIds) 
                                VALUES (@StudentId, @SemId, @Course, @Remarks, @FilePath, @SubIds, @PaidIds)";

                            await db.ExecuteAsync(insertSql, new
                            {
                                StudentId = studentId,
                                SemId = semId,
                                Course = course,
                                Remarks = remarks,
                                FilePath = fileName,
                                SubIds = subjectIdsString,
                                PaidIds = 0,
                            }, trans);
                        }

                        trans.Commit();
                        return Json(new { success = true });
                    }
                }
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = "System Error: " + ex.Message });
            }
        }

        // ==========================================
        // 4. DATABASE INITIALIZATION (Self-Healing)
        // ==========================================

        private async Task EnsureTablesExist()
        {
            using (var db = new SqlConnection(_conn))
            {
                string sql = @"
        IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Semesters')
            CREATE TABLE Semesters (Id INT PRIMARY KEY IDENTITY(1,1), SemesterName NVARCHAR(50));
        
        IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Subjects')
        BEGIN
            CREATE TABLE Subjects (
                Id INT PRIMARY KEY IDENTITY(1,1), 
                SubjectName NVARCHAR(200),
                SemesterId INT, -- Added this line
                Amount DECIMAL(18,2) DEFAULT 0,
                [Status] NVARCHAR(50) DEFAULT 'Unpaid'
            );
        END
        
        -- Check if SemesterId column exists in case table was created previously without it
        IF EXISTS (SELECT * FROM sys.tables WHERE name = 'Subjects') 
           AND NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('Subjects') AND name = 'SemesterId')
        BEGIN
            ALTER TABLE Subjects ADD SemesterId INT;
        END

        IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'StudentAcademics')
        BEGIN
            CREATE TABLE StudentAcademics (
                Id INT PRIMARY KEY IDENTITY(1,1),
                StudentId INT,
                SemesterId INT,
                CourseDescription NVARCHAR(MAX),
                AcademicRemarks NVARCHAR(MAX),
                AcademicFilePath NVARCHAR(MAX),
                SelectedSubjectIds NVARCHAR(MAX),
                PaidSubjectIds NVARCHAR(MAX)
            );
        END";
                await db.ExecuteAsync(sql);
            }
        }
            // ==========================================
            // 5. MARKS UPLOAD (EXCEL/CSV)
            // ==========================================

            [HttpPost]
            public async Task<IActionResult> UploadMarks(IFormFile ExcelFile)
            {
                if (ExcelFile == null || ExcelFile.Length == 0)
                {
                    TempData["Error"] = "Please select a valid CSV file.";
                    return RedirectToAction("StudentAcademic");
                }

                try
                {
                    using (var db = new SqlConnection(_conn))
                    {
                        await db.OpenAsync();

                        // Self-healing: Ensure the Marks column exists
                        string alterSql = @"
                IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID('StudentAcademics') AND name = 'Marks')
                BEGIN
                    ALTER TABLE StudentAcademics ADD Marks DECIMAL(5,2) NULL;
                END";
                        await db.ExecuteAsync(alterSql);

                        using (var reader = new StreamReader(ExcelFile.OpenReadStream()))
                        {
                            bool isHeader = true;
                            while (!reader.EndOfStream)
                            {
                                var line = await reader.ReadLineAsync();
                                if (isHeader) { isHeader = false; continue; } // Skip header row

                                var values = line.Split(',');
                                if (values.Length >= 3)
                                {
                                    // Expected CSV Format: StudentId, SemesterId, Marks
                                    var studentId = values[0].Trim();
                                    var semesterId = values[1].Trim();
                                    var marks = values[2].Trim();

                                    string updateSql = @"
                            UPDATE StudentAcademics 
                            SET Marks = @Marks 
                            WHERE StudentId = @StudentId AND SemesterId = @SemesterId";

                                    await db.ExecuteAsync(updateSql, new
                                    {
                                        Marks = marks,
                                        StudentId = studentId,
                                        SemesterId = semesterId
                                    });
                                }
                            }
                        }
                    }
                    TempData["Success"] = "Marks uploaded and updated successfully.";
                }
                catch (Exception ex)
                {
                    TempData["Error"] = "Error processing file: " + ex.Message;
                }

                return RedirectToAction("StudentAcademic");

            }
        }
    }
