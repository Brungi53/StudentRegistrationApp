
using System.ComponentModel.DataAnnotations.Schema;

namespace StudentRegistrationApp.Models
{
    public class EducationDetailModel
    {
        public int Id { get; set; }

        public int StudentId { get; set; }


        [ForeignKey("StudentId")]
        public StudentRegistrationModel? Students { get; set; }

        public string Qualification { get; set; }
        public string Institution { get; set; }
        public int YearOfPassing { get; set; }
        public double Percentage { get; set; }
    }
}
