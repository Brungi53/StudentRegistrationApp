 using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using OfficeOpenXml;
using SelectPdf;
using StudentRegistrationApp.Data;
using StudentRegistrationApp.Models;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Mail;
using System.Text;
using System.Threading.Tasks;
using Dapper;
namespace StudentRegistrationApp.Controllers
{
    public class StudentsController : Controller
    {
        private readonly ApplicationDbContext _context;

        public StudentsController(ApplicationDbContext context)
        {
            _context = context;
        }
        private readonly string _conn = @"Server=(localdb)\MSSQLLocalDB;Database=StudentRegistrationDB;Trusted_Connection=True;";

        [HttpGet]
        public IActionResult Auth()
        {
            string captcha = new Random().Next(1000, 9999).ToString();
            HttpContext.Session.SetString("CaptchaCode", captcha);
            ViewBag.CaptchaCode = captcha;
            return View();
        }
        public async Task<IActionResult> Dashboard()
        {

            var students = await _context.Students
                .Include(s => s.Attendances)
                .ToListAsync();

            return View(students);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult PostLogin(string FullName, string Mobile, string Email, string Password, string CaptchaInput)
        {
            string sessionCaptcha = HttpContext.Session.GetString("CaptchaCode");
            if (string.IsNullOrEmpty(CaptchaInput) || CaptchaInput != sessionCaptcha)
            {
                return Json(new { success = false, message = "Invalid Security CAPTCHA." });
            }

            var user = _context.StudentAccounts.FirstOrDefault(s =>
                s.FullName.Trim().ToLower() == (FullName ?? "").Trim().ToLower() &&
                s.MobileNumber.Trim() == (Mobile ?? "").Trim() &&
                s.Email.Trim().ToLower() == (Email ?? "").Trim().ToLower());

            if (user != null)
            {
                bool isPasswordValid = user.Password.StartsWith("$2")
                    ? BCrypt.Net.BCrypt.Verify(Password, user.Password)
                    : (user.Password == Password);

                if (isPasswordValid)
                {

                    if (user.PasswordLastChanged.HasValue)
                    {
                        var daysSinceChange = (DateTime.Now - user.PasswordLastChanged.Value).TotalDays;
                        if (daysSinceChange > 180) 
                        {
                            return Json(new
                            {
                                success = false,
                                needsPasswordReset = true,
                                message = "Your password has expired. For security, please reset it."
                            });
                        }
                    }


                    if (user.Status == 2) return Json(new { success = false, message = "You are rejected." });
                    if (user.Status == 0) return Json(new { success = false, message = "Pending approval." });

                    HttpContext.Session.SetString("UserName", user.FullName);
                    HttpContext.Session.SetString("UserEmail", user.Email);
                    return Json(new { success = true });
                }
            }

            return Json(new { success = false, message = "Authentication Failed." });
        }
        [HttpPost]
        public async Task<IActionResult> PostRegister([FromBody] StudentAccount model)
        {
            if (model == null) return Json(new { success = false, message = "Invalid data." });

            try
            {
                var normalizedEmail = model.Email.ToLower().Trim();
                var exists = _context.StudentAccounts.Any(s =>
                    s.Email.ToLower() == normalizedEmail ||
                    s.MobileNumber == model.MobileNumber.Trim());

                if (exists) return Json(new { success = false, message = "Email or Mobile already registered." });

                string hashedPass = BCrypt.Net.BCrypt.HashPassword(model.Password);

                var newStudent = new StudentAccount
                {
                    FullName = model.FullName.Trim(),
                    Email = normalizedEmail,
                    MobileNumber = model.MobileNumber.Trim(),
                    Password = hashedPass,
                    CreatedAt = DateTime.Now
                };

                _context.StudentAccounts.Add(newStudent);
                await _context.SaveChangesAsync();

                HttpContext.Session.SetString("UserEmail", newStudent.Email);
                return Json(new { success = true, message = "Account created!", studentId = newStudent.Id });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = "Error: " + ex.Message });
            }
        }


        public async Task<IActionResult> Index()
        {
            var students = await _context.Students.Include(s => s.EducationDetails).Include(s => s.WorkExperiences).ToListAsync();
            return View(students);
        }


        [HttpGet]
        public IActionResult Create()
        {
            return View(new StudentRegistrationModel());
        }



        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(StudentRegistrationModel model)
        {
            // Step 1: If form data is missing required fields, stop and return the view
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            try
            {
                
                if (model.DateOfBirth != default)
                {
                    var today = DateTime.Today;
                    var age = today.Year - model.DateOfBirth.Year;

                    // Adjust if birthday hasn't happened yet this year
                    if (model.DateOfBirth.Date > today.AddYears(-age)) age--;

                    model.Age = age;
                }
                else
                {
                   
                    ModelState.AddModelError("DateOfBirth", "Date of Birth is required to calculate Age.");
                    return View(model);
                }

                // Step 3: Handle Address Sync
                if (model.SameAsPermanent)
                {
                    model.CorrespondingAddress = model.PermanentAddress;
                }

                // Step 4: Save Student Main Record
                _context.Students.Add(model);
                await _context.SaveChangesAsync();

                // Step 5: Save Education Details
                if (model.EducationDetails != null && model.EducationDetails.Any())
                {
                    foreach (var edu in model.EducationDetails)
                    {
                        edu.Id = 0;
                        edu.StudentId = model.Id;
                        _context.EducationDetails.Add(edu);
                    }
                    await _context.SaveChangesAsync();
                }

                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                // Log the error using your existing method
                SaveException(ex);
                ModelState.AddModelError("", "An error occurred while saving: " + ex.Message);

                // Return view so the user doesn't lose their data (solves return path error)
                return View(model);
            }
        }
        public IActionResult Edit(int id)
        {
            var student = _context.Students.Include(s => s.EducationDetails).FirstOrDefault(s => s.Id == id);
            if (student == null) return NotFound();
            return View(student);
        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, StudentRegistrationModel model)
        {
            if (id != model.Id) return NotFound();
            if (!ModelState.IsValid) return View(model);

            var student = await _context.Students.Include(s => s.EducationDetails).FirstOrDefaultAsync(s => s.Id == id);
            if (student == null) return NotFound();


            student.FirstName = model.FirstName;
            student.LastName = model.LastName;
            student.MobileNumber = model.MobileNumber;
            student.DateOfBirth = model.DateOfBirth;


            if (student.DateOfBirth != default)
            {
                var today = DateTime.Today;
                var age = today.Year - student.DateOfBirth.Year;
                if (student.DateOfBirth.Date > today.AddYears(-age)) age--;
                student.Age = age;
            }



            await _context.SaveChangesAsync();
            return RedirectToAction(nameof(Index));
        }
        public async Task<IActionResult> Delete(int? id)
        {
            if (id == null) return NotFound();

            var student = await _context.Students
                .Include(s => s.EducationDetails)
                .FirstOrDefaultAsync(m => m.Id == id);

            if (student == null) return NotFound();

            return View(student);
        }
        [HttpPost, ActionName("DeleteConfirmed")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            var student = await _context.Students
                .Include(s => s.EducationDetails)
                .FirstOrDefaultAsync(s => s.Id == id);

            if (student != null)
            {
                _context.EducationDetails.RemoveRange(student.EducationDetails);
                _context.Students.Remove(student);
                await _context.SaveChangesAsync();
                TempData["DeleteSuccess"] = "Student record deleted successfully.";
            }

            return RedirectToAction(nameof(Index));
        }

        public async Task<IActionResult> Details(int? id)
        {
            if (id == null) return NotFound();

            var student = await _context.Students
                                         .Include(s => s.EducationDetails)
                                         .Include(s => s.WorkExperiences)
                                         .FirstOrDefaultAsync(s => s.Id == id);
            if (student == null) return NotFound();

            return View(student);
        }



        // --- ASSIGNMENT SECTION ---

        public async Task<IActionResult> AssignmentList()
        {
            var studentList = await _context.Students.ToListAsync();
            ViewBag.Students = studentList;
            return View(studentList);
        }

        [HttpPost]
        public async Task<IActionResult> AssignmentUpload(int studentId, IFormFile assignmentFile)
        {
            if (assignmentFile != null && assignmentFile.Length > 0)
            {
                if (assignmentFile.Length > 204800)
                {
                    TempData["Error"] = "File size exceeds 200KB limit.";
                    return RedirectToAction(nameof(AssignmentList));
                }

                var student = await _context.Students.FirstOrDefaultAsync(s => s.Id == studentId);
                if (student != null)
                {
                    string folder = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot/uploads/assignments");
                    if (!Directory.Exists(folder)) Directory.CreateDirectory(folder);

                    string fileName = Guid.NewGuid().ToString() + Path.GetExtension(assignmentFile.FileName);
                    string filePath = Path.Combine(folder, fileName);

                    using (var stream = new FileStream(filePath, FileMode.Create))
                    {
                        await assignmentFile.CopyToAsync(stream);
                    }

                    student.AssignmentPath = fileName;
                    await _context.SaveChangesAsync();
                    TempData["Success"] = "Uploaded!";
                }
            }
            return RedirectToAction(nameof(AssignmentList));
        }

        // --- ATTENDANCE SECTION ---

        public async Task<IActionResult> Attendance(string searchString, string searchDate)
        {
            DateTime date = string.IsNullOrEmpty(searchDate) ? DateTime.Today : DateTime.Parse(searchDate);
            ViewBag.SelectedDate = date.ToString("yyyy-MM-dd");

            var query = _context.Students.AsQueryable();
            if (!string.IsNullOrEmpty(searchString))
            {
                query = query.Where(s => s.FirstName.Contains(searchString) || s.HallTicketNumber.Contains(searchString));
            }

            var students = await query.Include(s => s.Attendances.Where(a => a.Date.Date == date.Date)).ToListAsync();
            return View(students);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CheckIn(int studentId)
        {
            var today = DateTime.Today;
            if (!await _context.Attendances.AnyAsync(a => a.StudentRegistrationModelId == studentId && a.Date.Date == today))
            {
                _context.Attendances.Add(new StudentAttendance { StudentRegistrationModelId = studentId, Date = today, CheckIn = DateTime.Now });
                await _context.SaveChangesAsync();
            }
            return RedirectToAction(nameof(Attendance));
        }

        [HttpPost]
        public async Task<IActionResult> CheckOut(int studentId)
        {
            var today = DateTime.Today;
            var record = await _context.Attendances.FirstOrDefaultAsync(a => a.StudentRegistrationModelId == studentId && a.Date == today);
            if (record != null && record.CheckOut == null)
            {
                record.CheckOut = DateTime.Now;
                await _context.SaveChangesAsync();
            }
            return RedirectToAction(nameof(Attendance));
        }

        public async Task<IActionResult> MonthlyCalendar(int studentId, int? month, int? year)
        {
            int targetMonth = month ?? DateTime.Now.Month;
            int targetYear = year ?? DateTime.Now.Year;

            var student = await _context.Students.FirstOrDefaultAsync(s => s.Id == studentId);
            if (student == null) return NotFound();


            var attendanceData = await _context.Attendances
                .Where(a => a.StudentRegistrationModelId == studentId &&
                            a.Date.Month == targetMonth &&
                            a.Date.Year == targetYear)
                .ToListAsync();

            ViewBag.StudentName = $"{student.FirstName} {student.LastName}";
            ViewBag.Month = targetMonth;
            ViewBag.Year = targetYear;
            ViewBag.StudentId = studentId;

            return PartialView("MonthlyCalendar", attendanceData);
        }


        // --- UTILS ---

        [HttpPost]
        public async Task<IActionResult> SendOTP([FromBody] OtpRequest request)
        {
            string otp = new Random().Next(100000, 999999).ToString();
            try
            {
                using (var client = new SmtpClient("smtp.gmail.com", 587))
                {
                    client.Credentials = new NetworkCredential("brungesh02@gmail.com", "zyzo oojz wdbb clmk");
                    client.EnableSsl = true;
                    var mail = new MailMessage
                    {
                        From = new MailAddress("brungesh02@gmail.com", "Student Support"),
                        Subject = "OTP Verification",
                        Body = $"Your OTP is: {otp}",
                        IsBodyHtml = true
                    };
                    mail.To.Add(request.Email);
                    await client.SendMailAsync(mail);
                }
                return Json(new { success = true, otp = otp });
            }
            catch (Exception ex) { return Json(new { success = false, message = ex.Message }); }
        }

        [HttpPost]
        public async Task<IActionResult> UpdatePassword([FromBody] UpdatePasswordRequest request)
        {
            var student = _context.StudentAccounts.FirstOrDefault(s => s.Email == request.Email);
            if (student != null)
            {
                // Restriction: New password cannot be the same as the current password
                if (BCrypt.Net.BCrypt.Verify(request.NewPassword, student.Password))
                {
                    return Json(new { success = false, message = "New password cannot be the same as your current password." });
                }

                student.Password = BCrypt.Net.BCrypt.HashPassword(request.NewPassword);


                student.PasswordLastChanged = DateTime.Now;

                await _context.SaveChangesAsync();
                return Json(new { success = true });
            }
            return Json(new { success = false, message = "User not found." });
        }
        private void SaveException(Exception ex)
        {
            try
            {
                string path = Path.Combine(Directory.GetCurrentDirectory(), "exception", $"Log_{DateTime.Now:yyyy-MM-dd}.txt");
                System.IO.File.AppendAllText(path, ex.Message);
            }
            catch { }
       }
        public IActionResult DownloadStudentPdf(int id)
        {
            var student = _context.Students
                .Include(s => s.EducationDetails)
                .Include(s => s.WorkExperiences)
                .FirstOrDefault(s => s.Id == id);

            if (student == null) return NotFound();

            var sb = new StringBuilder();

            sb.Append("<html><head>");
            sb.Append("<style>");
            sb.Append("body { font-family: 'Helvetica', sans-serif; color: #333; padding: 20px; }");
            sb.Append(".header { text-align: center; border-bottom: 2px solid #6366f1; padding-bottom: 10px; }");
            sb.Append(".section-title { color: #6366f1; font-size: 18px; margin-top: 20px; border-left: 4px solid #6366f1; padding-left: 10px; }");
            sb.Append("table { width: 100%; border-collapse: collapse; margin-top: 10px; }");
            sb.Append("th, td { border: 1px solid #e2e8f0; padding: 10px; text-align: left; }");
            sb.Append("th { background-color: #f1f5f9; }");
            sb.Append(".badge { background: #eef2ff; color: #4338ca; padding: 2px 8px; border-radius: 10px; font-size: 12px; }");
            sb.Append("</style></head><body>");

            sb.Append("<div class='header'>");
            sb.Append($"<h1>Student Profile: {student.FirstName} {student.LastName}</h1>");
            sb.Append($"<p>Hall Ticket: {student.HallTicketNumber} | District: {student.District}</p>");
            sb.Append("</div>");

            sb.Append("<div class='section-title'>Education Details</div>");
            sb.Append("<table><thead><tr><th>Qualification</th><th>Institution</th><th>Year</th><th>Percentage</th></tr></thead><tbody>");

            if (student.EducationDetails != null && student.EducationDetails.Any())
            {
                foreach (var edu in student.EducationDetails.OrderByDescending(e => e.YearOfPassing))
                {
                    sb.Append($"<tr><td>{edu.Qualification}</td><td>{edu.Institution}</td><td>{edu.YearOfPassing}</td><td>{edu.Percentage}%</td></tr>");
                }
            }
            else
            {
                sb.Append("<tr><td colspan='4'>No education records found.</td></tr>");
            }
            sb.Append("</tbody></table>");

            sb.Append("<div class='section-title'>Work Experience</div>");
            sb.Append("<table><thead><tr><th>Position</th><th>Company</th><th>Start Date</th></tr></thead><tbody>");

            if (student.WorkExperiences != null && student.WorkExperiences.Any())
            {
                foreach (var work in student.WorkExperiences.OrderByDescending(w => w.StartDate))
                {
                    sb.Append($"<tr><td>{work.Position}</td><td>{work.Company}</td><td>{work.StartDate:MMM yyyy}</td></tr>");
                }
            }
            else
            {
                sb.Append("<tr><td colspan='3'>Fresh Graduate / No Experience</td></tr>");
            }
            sb.Append("</tbody></table>");
            sb.Append("</body></html>");

          
            HtmlToPdf converter = new HtmlToPdf();
            PdfDocument doc = converter.ConvertHtmlString(sb.ToString());
            byte[] pdfBytes = doc.Save();
            doc.Close();

            return File(pdfBytes, "application/pdf", $"{student.FirstName}_{student.LastName}_Profile.pdf");
        }
    }

    public class OtpRequest { public string Email { get; set; } public string Flow { get; set; } }
    public class UpdatePasswordRequest { public string Email { get; set; } public string NewPassword { get; set; } }
}