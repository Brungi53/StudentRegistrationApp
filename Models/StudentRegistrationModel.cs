using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq;

namespace StudentRegistrationApp.Models
{
    public class StudentRegistrationModel
    {
        public int Id { get; set; }

        [Required]
        public string FirstName { get; set; }
        public string MiddleName { get; set; }
        [Required]
        public string LastName { get; set; }

        public DateTime DateOfBirth { get; set; }

        // Change this in your Models folder
        public int Age { get; set; }

        [Required]
        public string Gender { get; set; }

        [Required]
        public string HallTicketNumber { get; set; }

        [Required]
        public string MobileNumber { get; set; }

        [Required]
        public string Email { get; set; }

        [Required]
        public string PermanentAddress { get; set; }
        public bool SameAsPermanent { get; set; }
        [Required]
        public string CorrespondingAddress { get; set; }

        [Required]
        public string District { get; set; }
        [Required]
        public string Taluk { get; set; }

        public string? AssignmentPath { get; set; }



        public class OtpRequest
        {
            public string Email { get; set; }
        }



        public ICollection<EducationDetailModel> EducationDetails { get; set; } = new List<EducationDetailModel>();
        public ICollection<WorkExperienceModel> WorkExperiences { get; set; } = new List<WorkExperienceModel>();

        public ICollection<StudentAttendance> Attendances { get; set; } = new List<StudentAttendance>();

        public string TodayStatus
        {
            get
            {
                var todayRecord = Attendances?.FirstOrDefault(a => a.Date.Date == DateTime.Today);
                if (todayRecord == null) return "Absent";

                return todayRecord.IsPresent ? "Present" : "Incomplete/Late";
            }
        }
       
    }
}


