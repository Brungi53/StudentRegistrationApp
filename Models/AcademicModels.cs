using Microsoft.AspNetCore.Http;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace StudentRegistrationApp.Models
{
    // 1. BaseEntity (Stand-alone)
    public abstract class BaseEntity
    {
        public DateTime CreatedAt { get; set; } = DateTime.Now;
        public DateTime UpdatedAt { get; set; } = DateTime.Now;
    }

   
    public class Subject : BaseEntity
    {
        [Key]
        public int Id { get; set; }
        [Required]
        public string SubjectName { get; set; }
    }

    public class Semester : BaseEntity
    {
        public int Id { get; set; }
        public string SemesterName { get; set; }
    }

    public class StudentAcademic : BaseEntity
    {
        [Key]
        public int Id { get; set; }
        public int StudentId { get; set; }
        public int SemesterId { get; set; }
        public string? CourseDescription { get; set; }
        public string? AcademicRemarks { get; set; }
        public string? AcademicFilePath { get; set; }
        public string? SelectedSubjectIds { get; set; }
     }

   
    public class StudentAcademicViewModel
    {
        [Required(ErrorMessage = "Please select a student")]
        public int StudentId { get; set; }

        [Required(ErrorMessage = "Course description is required")]
        public string Course { get; set; }

        [Required(ErrorMessage = "Please select a semester")]
        public int SemesterId { get; set; }

        [Required(ErrorMessage = "Select at least one subject")]
        public List<int> SelectedSubjectIds { get; set; }

        public IFormFile? AcademicFile { get; set; }

        public string? Remarks { get; set; }
    }
}