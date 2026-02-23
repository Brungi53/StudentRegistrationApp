using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StudentRegistrationApp.Data;
using StudentRegistrationApp.Models;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace StudentRegistrationApp.Controllers
{
    public class AttendanceController : Controller
    {
        private readonly ApplicationDbContext _context;

        public AttendanceController(ApplicationDbContext context)
        {
            _context = context;
        }      
        public async Task<IActionResult> Index(string searchString, string searchDate)
        {  
            DateTime date = string.IsNullOrEmpty(searchDate) ? DateTime.Today : DateTime.Parse(searchDate);
            ViewBag.SelectedDate = date.ToString("yyyy-MM-dd");

            var query = _context.Students.AsQueryable();

            if (!string.IsNullOrEmpty(searchString))
            {
                query = query.Where(s => s.FirstName.Contains(searchString) || s.HallTicketNumber.Contains(searchString));
            }
            var students = await query
                .Include(s => s.Attendances.Where(a =>
                    a.Date.Date == date.Date ||
                    (a.Date.Year == date.Year && (a.Date.Month == 1 || a.Date.Month == 2))
                ))
                .ToListAsync();

            ViewBag.TotalWorkingDays = 35;

            return View(students);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CheckIn(int studentId)
        {
            var today = DateTime.Today;
          
            var exists = await _context.Attendances
                .AnyAsync(a => a.StudentRegistrationModelId == studentId && a.Date.Date == today);

            if (!exists)
            {
                _context.Attendances.Add(new StudentAttendance
                {
                    StudentRegistrationModelId = studentId,
                    Date = today,
                    CheckIn = DateTime.Now
                });
                await _context.SaveChangesAsync();
            }
            return RedirectToAction(nameof(Index));
        }
      
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CheckOut(int studentId)
        {
            var today = DateTime.Today;
            var record = await _context.Attendances
                .FirstOrDefaultAsync(a => a.StudentRegistrationModelId == studentId && a.Date == today);

            if (record != null && record.CheckOut == null)
            {
                record.CheckOut = DateTime.Now;
                await _context.SaveChangesAsync();
            }
            return RedirectToAction(nameof(Index));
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
    }
}