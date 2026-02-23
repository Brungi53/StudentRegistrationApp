using Dapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using MiniExcelLibs;
using System.Data;

namespace StudentRegistrationApp.Controllers
{
    public class MarksController : Controller
    {
        private readonly string _conn = @"Server=(localdb)\MSSQLLocalDB;Database=StudentRegistrationDB;Trusted_Connection=True;";

        public async Task<IActionResult> Index()
        {
            using (var db = new SqlConnection(_conn))
            {
                string sql = @"
                    SELECT 
                        u.StudentName, 
                        u.HallTicket, 
                        sem.SemesterName as Semester,
                        (SELECT STRING_AGG(sub.SubjectName, ',') 
                         FROM Subjects sub 
                         WHERE sub.Id IN (SELECT value FROM STRING_SPLIT(CAST(s.SelectedSubjectIds AS VARCHAR(MAX)), ','))) AS Subject,
                        s.Marks,
                        s.SelectedSubjectIds 
                    FROM StudentAcademics s
                    INNER JOIN UserLogin u ON s.StudentId = u.Id
                    INNER JOIN Semesters sem ON s.SemesterId = sem.Id
                    ORDER BY s.UpdatedAt DESC";

                var records = await db.QueryAsync<dynamic>(sql);
                return View(records);
            }
        }

        public async Task<IActionResult> RankedList(int? semesterId)
        {
            using (var db = new SqlConnection(_conn))
            {
                ViewBag.Semesters = await db.QueryAsync<dynamic>("SELECT Id, SemesterName FROM Semesters");
                ViewBag.SelectedSem = semesterId;

                string sql = @"
                    WITH SplitMarks AS (
                        SELECT s.StudentId, s.SemesterId, TRY_CAST(m.value AS FLOAT) as MarkValue
                        FROM StudentAcademics s
                        CROSS APPLY STRING_SPLIT(CAST(s.Marks AS nvarchar(max)), ',') AS m
                        WHERE s.Marks IS NOT NULL AND s.Marks <> ''
                    ),
                    StudentTotals AS (
                        SELECT u.StudentName, u.HallTicket, sem.SemesterName,
                            SUM(sm.MarkValue) AS TotalMarks,
                            sa.Marks as RawMarksString,
                            (SELECT STRING_AGG(sub.SubjectName, ',') 
                             FROM Subjects sub 
                             WHERE sub.Id IN (SELECT value FROM STRING_SPLIT(CAST(sa.SelectedSubjectIds AS VARCHAR(MAX)), ','))) AS Subjects,
                            CASE WHEN MIN(sm.MarkValue) < 38 THEN 'Fail' ELSE 'Pass' END AS ResultStatus
                        FROM SplitMarks sm
                        INNER JOIN UserLogin u ON sm.StudentId = u.Id
                        INNER JOIN Semesters sem ON sm.SemesterId = sem.Id
                        INNER JOIN StudentAcademics sa ON sa.StudentId = u.Id AND sa.SemesterId = sem.Id
                        WHERE (@SemId IS NULL OR sm.SemesterId = @SemId)
                        GROUP BY u.StudentName, u.HallTicket, sem.SemesterName, sa.SelectedSubjectIds, sa.Marks
                    )
                    SELECT *, RANK() OVER (ORDER BY TotalMarks DESC) as Rank
                    FROM StudentTotals ORDER BY Rank ASC";

                var records = await db.QueryAsync<dynamic>(sql, new { SemId = semesterId });
                return View(records);
            }
        }

        [HttpGet]
        public async Task<IActionResult> StudentMarks(string hallTicket)
        {
            if (string.IsNullOrEmpty(hallTicket)) return View(new List<dynamic>());

            using (var db = new SqlConnection(_conn))
            {
                string sql = @"
                    WITH StudentTotals AS (
                        SELECT sa.StudentId, SUM(TRY_CAST(m.value AS INT)) as TotalScore
                        FROM StudentAcademics sa
                        CROSS APPLY STRING_SPLIT(CAST(sa.Marks AS nvarchar(max)), ',') AS m
                        GROUP BY sa.StudentId
                    ),
                    RankedStudents AS (
                        SELECT StudentId, RANK() OVER (ORDER BY TotalScore DESC) as StudentRank
                        FROM StudentTotals
                    ),
                    SubjectList AS (
                        SELECT s.StudentId, s.SemesterId, LTRIM(RTRIM(sj.value)) AS SubId,
                        ROW_NUMBER() OVER (PARTITION BY s.StudentId, s.SemesterId ORDER BY (SELECT NULL)) AS Pos
                        FROM StudentAcademics s 
                        CROSS APPLY STRING_SPLIT(CAST(s.SelectedSubjectIds AS nvarchar(max)), ',') AS sj
                    ),
                    MarkList AS (
                        SELECT s.StudentId, s.SemesterId, LTRIM(RTRIM(m.value)) AS MarkVal,
                        ROW_NUMBER() OVER (PARTITION BY s.StudentId, s.SemesterId ORDER BY (SELECT NULL)) AS Pos
                        FROM StudentAcademics s 
                        CROSS APPLY STRING_SPLIT(CAST(s.Marks AS nvarchar(max)), ',') AS m
                    )
                    SELECT 
                        u.StudentName, 
                        sem.SemesterName, 
                        sub.SubjectName, 
                        ml.MarkVal AS MarkValue,
                        ra.Status AS RevalStatus,
                        rs.StudentRank
                    FROM SubjectList sl
                    JOIN MarkList ml ON sl.StudentId = ml.StudentId AND sl.Pos = ml.Pos AND sl.SemesterId = ml.SemesterId
                    INNER JOIN UserLogin u ON sl.StudentId = u.Id
                    LEFT JOIN Subjects sub ON sl.SubId = CAST(sub.Id AS nvarchar(100))
                    LEFT JOIN Semesters sem ON sl.SemesterId = sem.Id
                    OUTER APPLY (
                        SELECT TOP 1 Status
                        FROM RevaluationApplications
                        WHERE HallTicket = u.HallTicket AND SubjectName = sub.SubjectName
                        ORDER BY CreatedAt DESC
                    ) ra
                    LEFT JOIN RankedStudents rs ON sl.StudentId = rs.StudentId
                    WHERE u.HallTicket = @HT
                    ORDER BY sl.SemesterId ASC";

                var records = await db.QueryAsync<dynamic>(sql, new { HT = hallTicket.Trim() });
                ViewBag.SearchedHT = hallTicket;
                return View(records.ToList());
            }
        }

        public async Task<IActionResult> UploadMarksExcel(IFormFile MarksFile)
        {
            if (MarksFile == null || MarksFile.Length == 0) return RedirectToAction("Index");

            try
            {
                using (var stream = MarksFile.OpenReadStream())
                {
                    var rows = stream.Query(useHeaderRow: true).ToList();
                    using (var db = new SqlConnection(_conn))
                    {
                        await db.OpenAsync();
                        using (var transaction = db.BeginTransaction())
                        {
                            var subjectMap = (await db.QueryAsync<(string Id, string Name)>(
                                "SELECT Id, SubjectName FROM Subjects", transaction: transaction))
                                .ToDictionary(x => x.Name.Trim(), x => x.Id, StringComparer.OrdinalIgnoreCase);

                            var semesterMap = (await db.QueryAsync<(string Id, string Name)>(
                                "SELECT Id, SemesterName FROM Semesters", transaction: transaction))
                                .ToDictionary(x => x.Name.Trim(), x => x.Id, StringComparer.OrdinalIgnoreCase);

                            foreach (IDictionary<string, object> row in rows)
                            {
                                var rowData = new Dictionary<string, object>(row, StringComparer.OrdinalIgnoreCase);

                                string subjectNames = rowData["Subject"]?.ToString() ?? "";
                                var idList = subjectNames.Split(',')
                                    .Select(s => s.Trim())
                                    .Where(s => subjectMap.ContainsKey(s))
                                    .Select(s => subjectMap[s]);

                                string semName = rowData["Semester"]?.ToString()?.Trim();
                                if (!semesterMap.TryGetValue(semName, out var semId)) continue;

                                string updateSql = @"
                                    UPDATE StudentAcademics 
                                    SET SelectedSubjectIds = @Sids, Marks = @M, UpdatedAt = GETDATE() 
                                    WHERE StudentId = (SELECT Id FROM UserLogin WHERE HallTicket = @HT) 
                                    AND SemesterId = @SemId";

                                await db.ExecuteAsync(updateSql, new
                                {
                                    Sids = string.Join(",", idList),
                                    M = rowData["Marks"]?.ToString(),
                                    HT = rowData["HallTicket"]?.ToString(),
                                    SemId = semId
                                }, transaction);
                            }
                            transaction.Commit();
                        }
                    }
                }
                TempData["Success"] = "Upload Successful";
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Error: " + ex.Message;
            }
            return RedirectToAction("Index");
        }

        [HttpGet]
        public async Task<IActionResult> DownloadTemplate()
        {
            using (var db = new SqlConnection(_conn))
            {
                string sql = @"
                    SELECT 
                        u.HallTicket, 
                        (SELECT sem.SemesterName FROM Semesters sem WHERE sem.Id = s.SemesterId) AS Semester,
                        (SELECT STRING_AGG(sub.SubjectName, ', ') 
                         FROM Subjects sub 
                         WHERE sub.Id IN (SELECT value FROM STRING_SPLIT(CAST(s.SelectedSubjectIds AS VARCHAR(MAX)), ','))) AS Subject, 
                        '' AS Marks 
                    FROM StudentAcademics s
                    INNER JOIN UserLogin u ON s.StudentId = u.Id
                    ORDER BY u.HallTicket ASC";

                var data = await db.QueryAsync(sql);

                var memoryStream = new MemoryStream();
                memoryStream.SaveAs(data);
                memoryStream.Seek(0, SeekOrigin.Begin);

                return File(
                    memoryStream,
                    "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                    "Marks_Update_Template.xlsx"
                );
            }
        }
    }
}
