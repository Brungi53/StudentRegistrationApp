using Dapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using OfficeOpenXml;
using System.Text.RegularExpressions;

namespace StudentRegistrationApp.Controllers
{
    public class ExcelController : Controller
    {
        private readonly string _conn = @"Server=(localdb)\MSSQLLocalDB;Database=StudentRegistrationDB;Trusted_Connection=True;";

        public IActionResult Index()
        {
            return View("~/Views/ExcelUpload/Index.cshtml");
        }

        [HttpPost]
        public async Task<IActionResult> Upload(IFormFile file)
        {
            if (file == null || file.Length == 0)
                return Json(new { success = false, message = "No file selected." });

            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
            var errorList = new List<string>();
            var validRows = new List<Dictionary<string, object>>();
            bool fileHasErrors = false;

            try
            {
                using (var db = new SqlConnection(_conn))
                {
                    await db.OpenAsync();
                    using (var transaction = db.BeginTransaction())
                    {
                        
                        var dbSlNo = (await db.QueryAsync<string>("SELECT SlNo FROM [Student Details Upload]", transaction: transaction)).ToHashSet();
                        var dbNames = (await db.QueryAsync<string>("SELECT StudentName FROM [Student Details Upload]", transaction: transaction)).ToHashSet();
                        var dbHT = (await db.QueryAsync<string>("SELECT HallTicketNumber FROM [Student Details Upload]", transaction: transaction)).ToHashSet();

                      
                        var dbMob = (await db.QueryAsync<string>("SELECT MobileNumber FROM [Student Details Upload]", transaction: transaction)).ToHashSet();
                        var dbaltMob = (await db.QueryAsync<string>("SELECT AlternetMobileNumber FROM [Student Details Upload] WHERE AlternetMobileNumber IS NOT NULL", transaction: transaction)).ToHashSet();

                        var dbEmail = (await db.QueryAsync<string>("SELECT EmailId FROM [Student Details Upload]", transaction: transaction)).ToHashSet();
                        var dbaltEmail = (await db.QueryAsync<string>("SELECT AlternetEmailId FROM [Student Details Upload] WHERE AlternetEmailId IS NOT NULL", transaction: transaction)).ToHashSet();

                        var seenSlNo = new HashSet<string>();
                        var seenName = new HashSet<string>();
                        var seenHT = new HashSet<string>();
                        var seenMob = new HashSet<string>();
                        var seenEmail = new HashSet<string>();
                        var seenAltMob = new HashSet<string>();
                        var seenAltEmail = new HashSet<string>();

                        using (var stream = new MemoryStream())
                        {
                            await file.CopyToAsync(stream);
                            using (var package = new ExcelPackage(stream))
                            {
                                var sheet = package.Workbook.Worksheets[0];
                                var rowCount = sheet.Dimension?.Rows ?? 0;

                                string alphaPattern = @"^[a-zA-Z\s]+$";
                                string emailPattern = @"^[^@\s]+@[^@\s]+\.[^@\s]+$";

                                for (int row = 2; row <= rowCount; row++)
                                {
                                    var rowErrors = new List<string>();

                                  
                                    string slNo = sheet.Cells[row, 1].Value?.ToString()?.Trim() ?? "";
                                    string name = sheet.Cells[row, 2].Value?.ToString()?.Trim() ?? "";
                                    string hTicket = sheet.Cells[row, 3].Value?.ToString()?.Trim() ?? "";
                                    string course = sheet.Cells[row, 4].Value?.ToString()?.Trim() ?? "";
                                    string sem = sheet.Cells[row, 5].Value?.ToString()?.Trim() ?? "";
                                    string mob = sheet.Cells[row, 6].Value?.ToString()?.Trim() ?? "";
                                    string altMob = sheet.Cells[row, 7].Value?.ToString()?.Trim() ?? "";
                                    string email = sheet.Cells[row, 8].Value?.ToString()?.Trim() ?? "";
                                    string altEmail = sheet.Cells[row, 9].Value?.ToString()?.Trim() ?? "";
                                    string dobRaw = sheet.Cells[row, 11].Value?.ToString()?.Trim() ?? "";
                                    string pAddr = sheet.Cells[row, 12].Value?.ToString()?.Trim() ?? "";
                                    string cAddr = sheet.Cells[row, 13].Value?.ToString()?.Trim() ?? "";
                                    string pin = sheet.Cells[row, 14].Value?.ToString()?.Trim() ?? "";

                                   
                                    if (string.IsNullOrWhiteSpace(slNo)) rowErrors.Add("SlNo missing");
                                    if (string.IsNullOrWhiteSpace(name)) rowErrors.Add("Name missing");
                                    if (string.IsNullOrWhiteSpace(hTicket)) rowErrors.Add("HT missing");
                                    if (string.IsNullOrWhiteSpace(mob)) rowErrors.Add("Mobile missing");
                                    if (string.IsNullOrWhiteSpace(email)) rowErrors.Add("Email missing");
                                    if (string.IsNullOrWhiteSpace(pin)) rowErrors.Add("PinCode missing");

                                    if (!long.TryParse(slNo, out _)) rowErrors.Add("SlNo must be numeric");
                                    if (!Regex.IsMatch(name, alphaPattern)) rowErrors.Add("Name must be alphabets");
                                    if (!long.TryParse(mob, out _)) rowErrors.Add("Mobile must be numeric");
                                    if (!string.IsNullOrEmpty(altMob) && !long.TryParse(altMob, out _)) rowErrors.Add("Alt Mobile must be numeric");
                                    if (!Regex.IsMatch(email, emailPattern)) rowErrors.Add("Email format invalid");
                                    if (!string.IsNullOrEmpty(altEmail) && !Regex.IsMatch(altEmail, emailPattern)) rowErrors.Add("Alt Email format invalid");
                                    if (!int.TryParse(pin, out _) || pin.Length != 6) rowErrors.Add("PinCode must be 6 digits");

                                    
                                    if (!rowErrors.Any())
                                    {
                                        if (dbSlNo.Contains(slNo) || seenSlNo.Contains(slNo)) rowErrors.Add($"SlNo '{slNo}' (Duplicate)");
                                        if (dbNames.Contains(name) || seenName.Contains(name)) rowErrors.Add($"Name '{name}' (Duplicate)");
                                        if (dbHT.Contains(hTicket) || seenHT.Contains(hTicket)) rowErrors.Add($"HT '{hTicket}' (Duplicate)");

                                        
                                        if (dbMob.Contains(mob) || seenMob.Contains(mob) || dbaltMob.Contains(mob) || seenAltMob.Contains(mob))
                                            rowErrors.Add($"Mobile '{mob}' is already in use (Primary or Alt)");

                                        if (dbEmail.Contains(email) || seenEmail.Contains(email) || dbaltEmail.Contains(email) || seenAltEmail.Contains(email))
                                            rowErrors.Add($"Email '{email}' is already in use (Primary or Alt)");

                                    
                                        if (!string.IsNullOrEmpty(altMob))
                                        {
                                            if (altMob == mob) rowErrors.Add("Alt Mobile cannot be same as Primary Mobile");
                                            if (dbMob.Contains(altMob) || dbaltMob.Contains(altMob) || seenMob.Contains(altMob) || seenAltMob.Contains(altMob))
                                                rowErrors.Add($"Alt Mobile '{altMob}' is already in use");
                                        }

                                        if (!string.IsNullOrEmpty(altEmail))
                                        {
                                            if (altEmail == email) rowErrors.Add("Alt Email cannot be same as Primary Email");
                                            if (dbEmail.Contains(altEmail) || dbaltEmail.Contains(altEmail) || seenEmail.Contains(altEmail) || seenAltEmail.Contains(altEmail))
                                                rowErrors.Add($"Alt Email '{altEmail}' is already in use");
                                        }
                                    }

                                    if (rowErrors.Any())
                                    {
                                        fileHasErrors = true;
                                        errorList.Add($"<div><b>Line {row}:</b> {string.Join(" | ", rowErrors)}</div>");
                                    }
                                    else if (!fileHasErrors)
                                    {
                                        DateTime.TryParse(dobRaw, out DateTime dobDate);
                                        int age = DateTime.Now.Year - dobDate.Year;
                                        if (dobDate > DateTime.Now.AddYears(-age)) age--;

                                        validRows.Add(new Dictionary<string, object> {
                                            {"SlNo", slNo}, {"StudentName", name}, {"HallTicketNumber", hTicket},
                                            {"Course", course}, {"Semester", sem}, {"MobileNumber", mob},
                                            {"AlternetMobileNumber", altMob}, {"EmailId", email},
                                            {"AlternetEmailId", altEmail}, {"Age", age}, {"DOB", dobDate.ToString("yyyy-MM-dd")},
                                            {"PermanentAddress", pAddr}, {"CorrespondingAddress", cAddr}, {"PinCode", pin}
                                        });

                                       
                                        seenSlNo.Add(slNo); seenName.Add(name); seenHT.Add(hTicket);
                                        seenMob.Add(mob); seenEmail.Add(email);
                                        if (!string.IsNullOrEmpty(altMob)) seenAltMob.Add(altMob);
                                        if (!string.IsNullOrEmpty(altEmail)) seenAltEmail.Add(altEmail);
                                    }
                                }
                            }
                        }

                        if (!fileHasErrors && validRows.Any())
                        {
                            string sql = @"INSERT INTO [Student Details Upload] 
                                         (SlNo, StudentName, HallTicketNumber, Course, Semester, MobileNumber, AlternetMobileNumber, EmailId, AlternetEmailId, Age, DOB, PermanentAddress, CorrespondingAddress, PinCode, CreatedDate) 
                                         VALUES (@SlNo, @StudentName, @HallTicketNumber, @Course, @Semester, @MobileNumber, @AlternetMobileNumber, @EmailId, @AlternetEmailId, @Age, @DOB, @PermanentAddress, @CorrespondingAddress, @PinCode, GETDATE())";

                            foreach (var rowData in validRows)
                            {
                                await db.ExecuteAsync(sql, new DynamicParameters(rowData), transaction: transaction);
                            }
                            transaction.Commit();
                            return Json(new { success = true, message = $"✅ Success: {validRows.Count} rows imported." });
                        }
                        else
                        {
                            transaction.Rollback();
                            return Json(new { success = false, message = "Validation errors found.", details = string.Join("", errorList) });
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = "System Error: " + ex.Message });
            }
        }

        [HttpPost]
        public async Task<IActionResult> CleanTable()
        {
            try
            {
                using (var db = new SqlConnection(_conn))
                {
                    await db.ExecuteAsync("TRUNCATE TABLE [Student Details Upload]");
                }
                return Json(new { success = true, message = "Table cleaned successfully." });
            }
            catch (Exception ex) { return Json(new { success = false, message = ex.Message }); }
        }
    }
}