using Microsoft.AspNetCore.Mvc;
using StudentRegistrationApp.Data;
using StudentRegistrationApp.Models;
using Microsoft.EntityFrameworkCore;

namespace StudentRegistrationApp.Controllers
{
    public class WorkExperienceController : Controller
    {
        private readonly ApplicationDbContext _context;

        public WorkExperienceController(ApplicationDbContext context)
        {
            _context = context;
        }

        [HttpGet]
        public IActionResult Index(int? studentId)
        {
            if (studentId == null)
            {
                var students = _context.Students.ToList();
                return View("SelectStudent", students);
            }

            var student = _context.Students.FirstOrDefault(s => s.Id == studentId);
            if (student == null) return NotFound();

            var experiences = _context.WorkExperiences.Where(w => w.StudentId == studentId).ToList();

            var viewModel = new WorkExperienceVM
            {
                StudentId = studentId.Value,
                StudentName = $"{student.FirstName} {student.LastName}",
                WorkExperiences = experiences,
                NewExperience = new WorkExperienceModel { StudentId = studentId.Value }
            };

            return View("Index", viewModel);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Create(WorkExperienceVM vm)
        {
            if (vm.NewExperience != null)
            {
                vm.NewExperience.StudentId = vm.StudentId;
                _context.WorkExperiences.Add(vm.NewExperience);
                _context.SaveChanges();
            }
            return RedirectToAction("Index", new { studentId = vm.StudentId });
        }
        [HttpGet]
        public IActionResult ExportAll()
        {

            var allData = _context.WorkExperiences
                                  .Include(w => w.Student)
                                  .ToList();

            return View(allData);
        }
    }
}

