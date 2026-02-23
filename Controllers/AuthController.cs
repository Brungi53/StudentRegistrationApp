using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Dapper;
using StudentRegistrationApp.Models;
using System.Net;
using System.Net.Mail;
using Microsoft.AspNetCore.Http;

namespace StudentRegistrationApp.Controllers
{
    public class AuthController : Controller
    {
        private readonly string _connectionString;

        public AuthController(IConfiguration configuration)
        {
            _connectionString = configuration.GetConnectionString("DefaultConnection");
        }

        // --- VIEW ACTIONS ---

        [HttpGet]
        public IActionResult Login()
        {
            // Set initial CAPTCHA for the login page
            string captcha = new Random().Next(1000, 9999).ToString();
            HttpContext.Session.SetString("CaptchaCode", captcha);
            ViewBag.CaptchaCode = captcha;
            return View();
        }

        [HttpGet]
        public IActionResult RefreshCaptcha()
        {
            string code = new Random().Next(1000, 9999).ToString();
            HttpContext.Session.SetString("CaptchaCode", code);
            return Content(code);
        }

        // --- AUTHENTICATION LOGIC ---

        [HttpPost]
        public async Task<IActionResult> PostLogin([FromBody] LoginRequest request)
        {
            // 1. Validate CAPTCHA
            string sessionCaptcha = HttpContext.Session.GetString("CaptchaCode");
            if (string.IsNullOrEmpty(request.CaptchaInput) || request.CaptchaInput != sessionCaptcha)
            {
                return Json(new { success = false, message = "Invalid Security CAPTCHA." });
            }

            using var db = new SqlConnection(_connectionString);

            // 2. Fetch user matching details
            const string sql = @"SELECT * FROM StudentAccounts 
                                 WHERE LOWER(TRIM(Email)) = LOWER(TRIM(@Email)) 
                                 AND TRIM(MobileNumber) = TRIM(@Mobile)
                                 AND LOWER(TRIM(FullName)) = LOWER(TRIM(@FullName))";

            var user = await db.QueryFirstOrDefaultAsync<StudentAccount>(sql, new
            {
                request.Email,
                request.Mobile,
                request.FullName
            });

            if (user != null)
            {
                // 3. Verify Hashed Password
                bool isPasswordValid = BCrypt.Net.BCrypt.Verify(request.Password, user.Password);

                if (isPasswordValid)
                {
                    // Check account approval status
                    if (user.Status == 0) return Json(new { success = false, message = "Account pending admin approval." });
                    if (user.Status == 2) return Json(new { success = false, message = "Access Denied: Account Rejected." });

                    // Check Password Expiry (180 days)
                    if (user.PasswordLastChanged.HasValue && (DateTime.Now - user.PasswordLastChanged.Value).TotalDays > 180)
                    {
                        return Json(new { success = false, needsPasswordReset = true, message = "Your password has expired." });
                    }

                    // 4. Set Session variables for Navbar logic
                    HttpContext.Session.SetString("UserName", user.FullName);
                    HttpContext.Session.SetString("UserEmail", user.Email);

                    return Json(new { success = true });
                }
            }

            return Json(new { success = false, message = "Authentication Failed: Details do not match." });
        }

        [HttpPost]
        public async Task<IActionResult> PostRegister([FromBody] StudentAccount student)
        {
            using var db = new SqlConnection(_connectionString);

            // 1. Check for existing email
            const string checkSql = "SELECT COUNT(1) FROM StudentAccounts WHERE Email = @Email";
            if (await db.ExecuteScalarAsync<int>(checkSql, new { student.Email }) > 0)
                return Json(new { success = false, message = "Email already registered." });

            // 2. Prepare Data
            student.Password = BCrypt.Net.BCrypt.HashPassword(student.Password);
            student.Status = 0; // Default to Pending
            student.CreatedAt = DateTime.Now;
            student.PasswordLastChanged = DateTime.Now;

            const string insertSql = @"INSERT INTO StudentAccounts (FullName, MobileNumber, Email, Password, Status, PasswordLastChanged, CreatedAt)
                                       VALUES (@FullName, @MobileNumber, @Email, @Password, @Status, @PasswordLastChanged, @CreatedAt)";

            await db.ExecuteAsync(insertSql, student);
            return Json(new { success = true });
        }

        // --- VERIFICATION LOGIC ---

        [HttpPost]
        public async Task<IActionResult> SendOTP([FromBody] OtpRequest request)
        {
            if (string.IsNullOrEmpty(request.Email))
            {
                return Json(new { success = false, message = "Email address is required." });
            }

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
                        Body = $"<div style='font-family: sans-serif;'><h2>Verification Code</h2><p>Your OTP is: <b>{otp}</b></p></div>",
                        IsBodyHtml = true
                    };

                    mail.To.Add(request.Email);
                    await client.SendMailAsync(mail);
                }

                // Important: Return OTP so frontend can validate, or store in session
                return Json(new { success = true, otp = otp });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = "Email failed to send: " + ex.Message });
            }
        }

        [HttpPost]
        public async Task<IActionResult> UpdatePassword([FromBody] UpdatePasswordRequest request)
        {
            using var db = new SqlConnection(_connectionString);
            string newHash = BCrypt.Net.BCrypt.HashPassword(request.NewPassword);

            const string sql = "UPDATE StudentAccounts SET Password = @Password, PasswordLastChanged = GETDATE() WHERE Email = @Email";
            await db.ExecuteAsync(sql, new { Password = newHash, request.Email });

            return Json(new { success = true });
        }

        // --- LOGOUT ---

        public IActionResult Logout()
        {
            // Clears all session data (UserName, UserEmail, AdminAuth, etc.)
            HttpContext.Session.Clear();
            return RedirectToAction("Login", "Auth");
        }
    }
}