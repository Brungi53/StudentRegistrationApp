using Dapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace StudentRegistrationApp.Controllers
{
    public class PromotionController : Controller
    {
        private readonly string _conn = @"Server=(localdb)\MSSQLLocalDB;Database=StudentRegistrationDB;Trusted_Connection=True;";

        // ══════════════════════════════════════════════════════════════════
        // SHARED — Semester Promotion list
        // Admin  → Promote button → fee modal → ConfirmPromotion POST
        // Student→ Request Promotion button → RequestPromotion POST
        // ══════════════════════════════════════════════════════════════════
        public async Task<IActionResult> SemesterPromotion(int? semesterId)
        {
            using var db = new SqlConnection(_conn);

            bool isAdmin = HttpContext.Session.GetString("AdminAuth") == "true";
            ViewBag.IsAdmin = isAdmin;
            ViewBag.Semesters = await db.QueryAsync<dynamic>("SELECT Id, SemesterName FROM Semesters ORDER BY Id ASC");
            ViewBag.SelectedSem = semesterId;

            string sql = @"
WITH SplitMarks AS (
    SELECT s.StudentId, s.SemesterId, TRY_CAST(m.value AS FLOAT) AS MarkValue
    FROM StudentAcademics s
    CROSS APPLY STRING_SPLIT(CAST(s.Marks AS nvarchar(max)), ',') AS m
    WHERE s.Marks IS NOT NULL AND s.Marks <> ''
),
StudentResult AS (
    SELECT sm.StudentId, sm.SemesterId,
           CASE WHEN MIN(sm.MarkValue) >= 38 THEN 'Pass' ELSE 'Fail' END AS OverallResult,
           SUM(sm.MarkValue) AS TotalMarks,
           AVG(sm.MarkValue) AS AvgMarks,
           MIN(sm.MarkValue) AS MinMark
    FROM SplitMarks sm
    GROUP BY sm.StudentId, sm.SemesterId
)
SELECT
    u.StudentName, u.HallTicket,
    sem.SemesterName, sem.Id AS SemesterId,
    ISNULL(nextsem.SemesterName, 'Final Semester Completed') AS NextSemesterName,
    nextsem.Id AS NextSemesterId,
    (SELECT STRING_AGG(sub.SubjectName, ', ')
     FROM Subjects sub
     WHERE sub.Id IN (SELECT value FROM STRING_SPLIT(CAST(sa.SelectedSubjectIds AS VARCHAR(MAX)), ','))) AS Subjects,
    sa.Marks AS RawMarks,
    sr.OverallResult, sr.TotalMarks, sr.AvgMarks, sr.MinMark,
    ISNULL((
        SELECT TOP 1 ApprovalStatus FROM StudentFees sf
        WHERE sf.StudentId = u.Id AND sf.SemesterId = nextsem.Id
    ), 'None') AS PromotionStatus
FROM StudentResult sr
INNER JOIN UserLogin u ON sr.StudentId = u.Id
INNER JOIN Semesters sem ON sr.SemesterId = sem.Id
INNER JOIN StudentAcademics sa ON sa.StudentId = u.Id AND sa.SemesterId = sem.Id
LEFT JOIN Semesters nextsem ON nextsem.Id = (
    SELECT TOP 1 Id FROM Semesters WHERE Id > sem.Id ORDER BY Id ASC
)
WHERE (@SemId IS NULL OR sr.SemesterId = @SemId)
ORDER BY sr.OverallResult DESC, u.StudentName ASC";

            var records = (await db.QueryAsync<dynamic>(sql, new { SemId = semesterId })).ToList();

            ViewBag.TotalStudents = records.Count;
            ViewBag.PassCount = records.Count(r => r.OverallResult == "Pass");
            ViewBag.FailCount = records.Count(r => r.OverallResult == "Fail");
            ViewBag.PassRate = records.Count > 0
                ? Math.Round((double)records.Count(r => r.OverallResult == "Pass") / records.Count * 100, 1) : 0;
            ViewBag.PendingApprovals = await db.ExecuteScalarAsync<int>(
                "SELECT COUNT(DISTINCT StudentId) FROM StudentFees WHERE ApprovalStatus = 'Requested'");

            // Fee data for admin modal
            try
            {
                var feeRows = (await db.QueryAsync<dynamic>(@"
                    SELECT SemesterId, FeeName,
                           CAST(Amount AS DECIMAL(10,2)) AS Amount,
                           CAST(ISNULL(IsPaid,0) AS INT) AS IsPaid
                    FROM SemesterFees ORDER BY SemesterId, FeeName")).ToList();

                var feeDict = feeRows
                    .GroupBy(f => (int)f.SemesterId)
                    .ToDictionary(
                        g => g.Key,
                        g => g.Select(f => new
                        {
                            FeeName = (string)f.FeeName,
                            Amount = (decimal)f.Amount,
                            IsPaid = (int)f.IsPaid == 1
                        }).ToList());

                ViewBag.FeeDataJson = System.Text.Json.JsonSerializer.Serialize(feeDict);
            }
            catch { ViewBag.FeeDataJson = "{}"; }

            return View(records);
        }

        // ══════════════════════════════════════════════════════════════════
        // STUDENT — Request promotion
        // Inserts StudentFees rows with ApprovalStatus = 'Requested'
        // Does NOT enroll in next semester yet (admin must approve first)
        // ══════════════════════════════════════════════════════════════════
        [HttpPost]
        public async Task<IActionResult> RequestPromotion(string hallTicket, int currentSemesterId, int nextSemesterId)
        {
            if (string.IsNullOrEmpty(hallTicket))
            {
                TempData["Error"] = "Invalid request.";
                return RedirectToAction("SemesterPromotion");
            }

            using var db = new SqlConnection(_conn);

            int studentId = await db.ExecuteScalarAsync<int>(
                "SELECT Id FROM UserLogin WHERE HallTicket = @HT", new { HT = hallTicket });

            if (studentId == 0)
            {
                TempData["Error"] = "Student not found.";
                return RedirectToAction("SemesterPromotion");
            }

            // Prevent duplicate requests
            int alreadyExists = await db.ExecuteScalarAsync<int>(@"
                SELECT COUNT(1) FROM StudentFees
                WHERE StudentId = @SId AND SemesterId = @NextSem",
                new { SId = studentId, NextSem = nextSemesterId });

            if (alreadyExists > 0)
            {
                TempData["Error"] = "Promotion already requested or approved for this semester.";
                return RedirectToAction("SemesterPromotion", new { semesterId = currentSemesterId });
            }

            // Insert fee rows as 'Requested'
            var semFees = (await db.QueryAsync<dynamic>(
                "SELECT FeeName, Amount FROM SemesterFees WHERE SemesterId = @SemId",
                new { SemId = nextSemesterId })).ToList();

            if (!semFees.Any())
            {
                // No fees configured — insert placeholder so admin sees the request
                await db.ExecuteAsync(@"
                    INSERT INTO StudentFees (StudentId, SemesterId, FeeName, Amount, IsPaid, CreatedAt, ApprovalStatus)
                    VALUES (@SId, @NextSem, 'Promotion Request', 0, 0, GETDATE(), 'Requested')",
                    new { SId = studentId, NextSem = nextSemesterId });
            }
            else
            {
                foreach (var fee in semFees)
                {
                    await db.ExecuteAsync(@"
                        INSERT INTO StudentFees (StudentId, SemesterId, FeeName, Amount, IsPaid, CreatedAt, ApprovalStatus)
                        VALUES (@SId, @NextSem, @FName, @Amt, 0, GETDATE(), 'Requested')",
                        new { SId = studentId, NextSem = nextSemesterId, FName = (string)fee.FeeName, Amt = (decimal)fee.Amount });
                }
            }

            string nextSemName = await db.ExecuteScalarAsync<string>(
                "SELECT SemesterName FROM Semesters WHERE Id = @Id", new { Id = nextSemesterId }) ?? "next semester";

            TempData["Success"] = $"✔ Promotion request sent to admin for {nextSemName}. Please wait for approval.";
            return RedirectToAction("SemesterPromotion", new { semesterId = currentSemesterId });
        }

        // ══════════════════════════════════════════════════════════════════
        // ADMIN — Pending approvals list page
        // Shows all students with ApprovalStatus = 'Requested'
        // ══════════════════════════════════════════════════════════════════
        public async Task<IActionResult> PendingApprovals()
        {
            using var db = new SqlConnection(_conn);

            var requests = (await db.QueryAsync<dynamic>(@"
                SELECT DISTINCT
                    u.StudentName, u.HallTicket,
                    sf.StudentId, sf.SemesterId,
                    sem.SemesterName AS NextSemesterName,
                    prevsem.Id AS CurrentSemesterId,
                    prevsem.SemesterName AS CurrentSemesterName,
                    SUM(sf.Amount) OVER (PARTITION BY sf.StudentId, sf.SemesterId) AS TotalFee,
                    MIN(sf.CreatedAt) OVER (PARTITION BY sf.StudentId, sf.SemesterId) AS RequestedAt
                FROM StudentFees sf
                INNER JOIN UserLogin u ON sf.StudentId = u.Id
                INNER JOIN Semesters sem ON sf.SemesterId = sem.Id
                LEFT JOIN Semesters prevsem ON prevsem.Id = (
                    SELECT TOP 1 Id FROM Semesters WHERE Id < sem.Id ORDER BY Id DESC
                )
                WHERE sf.ApprovalStatus = 'Requested'
                ORDER BY RequestedAt ASC")).ToList();

            return View(requests);
        }

        // ══════════════════════════════════════════════════════════════════
        // ADMIN — GET ConfirmPromotion
        // Review fee details before approving (modal already handles this,
        // but this page is available if navigated to directly)
        // ══════════════════════════════════════════════════════════════════
        [HttpGet]
        public async Task<IActionResult> ConfirmPromotion(string hallTicket, int currentSemesterId, int nextSemesterId)
        {
            if (string.IsNullOrEmpty(hallTicket))
            {
                TempData["Error"] = "Invalid student.";
                return RedirectToAction("SemesterPromotion");
            }

            using var db = new SqlConnection(_conn);

            var student = await db.QueryFirstOrDefaultAsync<dynamic>(
                "SELECT Id, StudentName, HallTicket FROM UserLogin WHERE HallTicket = @HT",
                new { HT = hallTicket });

            if (student == null)
            {
                TempData["Error"] = "Student not found.";
                return RedirectToAction("SemesterPromotion");
            }

            var currentSem = await db.QueryFirstOrDefaultAsync<dynamic>(
                "SELECT Id, SemesterName FROM Semesters WHERE Id = @Id", new { Id = currentSemesterId });

            var nextSem = await db.QueryFirstOrDefaultAsync<dynamic>(
                "SELECT Id, SemesterName FROM Semesters WHERE Id = @Id", new { Id = nextSemesterId });

            // Try student-specific fees first, fall back to SemesterFees template
            var feeComponents = (await db.QueryAsync<dynamic>(@"
                SELECT FeeName, Amount, IsPaid, ApprovalStatus FROM StudentFees
                WHERE SemesterId = @SemId
                AND StudentId = (SELECT Id FROM UserLogin WHERE HallTicket = @HT)",
                new { SemId = nextSemesterId, HT = hallTicket })).ToList();

            if (!feeComponents.Any())
            {
                feeComponents = (await db.QueryAsync<dynamic>(@"
                    SELECT FeeName, Amount, 0 AS IsPaid, 'Pending' AS ApprovalStatus
                    FROM SemesterFees WHERE SemesterId = @SemId",
                    new { SemId = nextSemesterId })).ToList();
            }

            ViewBag.Student = student;
            ViewBag.CurrentSem = currentSem;
            ViewBag.NextSem = nextSem;
            ViewBag.FeeComponents = feeComponents;
            ViewBag.TotalFee = feeComponents.Sum(f => (decimal)f.Amount);
            ViewBag.HallTicket = hallTicket;
            ViewBag.CurrentSemId = currentSemesterId;
            ViewBag.NextSemId = nextSemesterId;

            return View();
        }

        // ══════════════════════════════════════════════════════════════════
        // ADMIN — POST ConfirmPromotion
        // Enrolls student in next semester + sets ApprovalStatus = 'Approved'
        // Handles both: admin-initiated and student-requested promotions
        // ══════════════════════════════════════════════════════════════════
        [HttpPost]
        [ActionName("ConfirmPromotion")]
        public async Task<IActionResult> ConfirmPromotionPost(string hallTicket, int currentSemesterId, int nextSemesterId)
        {
            if (string.IsNullOrEmpty(hallTicket))
            {
                TempData["Error"] = "Invalid student.";
                return RedirectToAction("SemesterPromotion");
            }

            using var db = new SqlConnection(_conn);

            int studentId = await db.ExecuteScalarAsync<int>(
                "SELECT Id FROM UserLogin WHERE HallTicket = @HT", new { HT = hallTicket });

            if (studentId == 0)
            {
                TempData["Error"] = "Student not found.";
                return RedirectToAction("SemesterPromotion");
            }

            // Step 1: Enroll in next semester academics
            int academicExists = await db.ExecuteScalarAsync<int>(@"
                SELECT COUNT(1) FROM StudentAcademics
                WHERE StudentId = @SId AND SemesterId = @NextSem",
                new { SId = studentId, NextSem = nextSemesterId });

            if (academicExists == 0)
            {
                await db.ExecuteAsync(@"
                    INSERT INTO StudentAcademics (StudentId, SemesterId, SelectedSubjectIds, Marks, UpdatedAt)
                    VALUES (@SId, @NextSem, '', '', GETDATE())",
                    new { SId = studentId, NextSem = nextSemesterId });
            }

            // Step 2: Insert fee rows if not already present (admin-initiated flow)
            var semFees = (await db.QueryAsync<dynamic>(
                "SELECT FeeName, Amount FROM SemesterFees WHERE SemesterId = @SemId",
                new { SemId = nextSemesterId })).ToList();

            foreach (var fee in semFees)
            {
                int feeExists = await db.ExecuteScalarAsync<int>(@"
                    SELECT COUNT(1) FROM StudentFees
                    WHERE StudentId = @SId AND SemesterId = @SemId AND FeeName = @FName",
                    new { SId = studentId, SemId = nextSemesterId, FName = (string)fee.FeeName });

                if (feeExists == 0)
                {
                    await db.ExecuteAsync(@"
                        INSERT INTO StudentFees (StudentId, SemesterId, FeeName, Amount, IsPaid, CreatedAt, ApprovalStatus)
                        VALUES (@SId, @SemId, @FName, @Amt, 0, GETDATE(), 'Approved')",
                        new { SId = studentId, SemId = nextSemesterId, FName = (string)fee.FeeName, Amt = (decimal)fee.Amount });
                }
            }

            // Step 3: Mark ALL fee rows for this student+semester as Approved
            // (covers student-requested rows that already exist)
            await db.ExecuteAsync(@"
                UPDATE StudentFees SET ApprovalStatus = 'Approved'
                WHERE StudentId = @SId AND SemesterId = @SemId",
                new { SId = studentId, SemId = nextSemesterId });

            string nextSemName = await db.ExecuteScalarAsync<string>(
                "SELECT SemesterName FROM Semesters WHERE Id = @Id",
                new { Id = nextSemesterId }) ?? "next semester";

            TempData["Success"] = $"✔ {hallTicket} promoted to {nextSemName} and approved.";
            return RedirectToAction("PendingApprovals");
        }

        // ══════════════════════════════════════════════════════════════════
        // ADMIN — POST RejectPromotion
        // Deletes student's 'Requested' fee rows so they can request again
        // ══════════════════════════════════════════════════════════════════
        [HttpPost]
        public async Task<IActionResult> RejectPromotion(string hallTicket, int nextSemesterId)
        {
            using var db = new SqlConnection(_conn);

            int studentId = await db.ExecuteScalarAsync<int>(
                "SELECT Id FROM UserLogin WHERE HallTicket = @HT", new { HT = hallTicket });

            await db.ExecuteAsync(@"
                DELETE FROM StudentFees
                WHERE StudentId = @SId AND SemesterId = @SemId AND ApprovalStatus = 'Requested'",
                new { SId = studentId, SemId = nextSemesterId });

            TempData["Success"] = $"Promotion request for {hallTicket} has been rejected.";
            return RedirectToAction("PendingApprovals");
        }

        // ══════════════════════════════════════════════════════════════════
        // ADMIN — POST PromoteAll
        // Bulk promotes all passing students + inserts Approved fee rows
        // ══════════════════════════════════════════════════════════════════
        [HttpPost]
        public async Task<IActionResult> PromoteAll(int semesterId, int nextSemesterId)
        {
            using var db = new SqlConnection(_conn);

            // Enroll all passing students in next semester academics
            int promoted = await db.ExecuteAsync(@"
WITH SplitMarks AS (
    SELECT s.StudentId, s.SemesterId, TRY_CAST(m.value AS FLOAT) AS MarkValue
    FROM StudentAcademics s
    CROSS APPLY STRING_SPLIT(CAST(s.Marks AS nvarchar(max)), ',') AS m
    WHERE s.Marks IS NOT NULL AND s.Marks <> ''
),
PassingStudents AS (
    SELECT StudentId FROM SplitMarks WHERE SemesterId = @SemId
    GROUP BY StudentId HAVING MIN(MarkValue) >= 38
)
INSERT INTO StudentAcademics (StudentId, SemesterId, SelectedSubjectIds, Marks, UpdatedAt)
SELECT ps.StudentId, @NextSem, '', '', GETDATE() FROM PassingStudents ps
WHERE NOT EXISTS (
    SELECT 1 FROM StudentAcademics sa2
    WHERE sa2.StudentId = ps.StudentId AND sa2.SemesterId = @NextSem
)", new { SemId = semesterId, NextSem = nextSemesterId });

            // Bulk insert Approved fee rows for all promoted students
            await db.ExecuteAsync(@"
INSERT INTO StudentFees (StudentId, SemesterId, FeeName, Amount, IsPaid, CreatedAt, ApprovalStatus)
SELECT sa.StudentId, @NextSem, sf.FeeName, sf.Amount, 0, GETDATE(), 'Approved'
FROM StudentAcademics sa
CROSS JOIN SemesterFees sf
WHERE sa.SemesterId = @NextSem AND sf.SemesterId = @NextSem
AND NOT EXISTS (
    SELECT 1 FROM StudentFees sff
    WHERE sff.StudentId = sa.StudentId AND sff.SemesterId = @NextSem AND sff.FeeName = sf.FeeName
)", new { NextSem = nextSemesterId });

            TempData["Success"] = $"✔ {promoted} student(s) promoted and approved!";
            return RedirectToAction("SemesterPromotion", new { semesterId });
        }
    }
}