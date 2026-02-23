using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace StudentRegistrationApp.Models
{
    public class StudentAttendance
    {
        public int Id { get; set; }
        public int StudentRegistrationModelId { get; set; }
      

        [DataType(DataType.Date)]
        public DateTime Date { get; set; } = DateTime.Today;

        public DateTime? CheckIn { get; set; }
        public DateTime? CheckOut { get; set; }

        [NotMapped]
        public bool IsPresent
        {
            get
            {
                if (CheckIn.HasValue && CheckOut.HasValue)
                {
                    var duration = CheckOut.Value - CheckIn.Value;
                    // Logic: Must check in before 10:00 AM and stay for at least 8 hours
                    return CheckIn.Value.TimeOfDay <= new TimeSpan(10, 0, 0) &&
                           duration.TotalHours >= 8;
                }
                return false;
            }
        }
    }
}