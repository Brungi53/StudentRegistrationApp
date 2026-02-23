using System.ComponentModel.DataAnnotations;

namespace StudentRegistrationApp.Models
{
    public class StudentAccount
    {
        public int Id { get; set; }
        public string FullName { get; set; }
        public string MobileNumber { get; set; }
        public string Email { get; set; }
        public string Password { get; set; }
        public byte Status { get; set; } // 0=Pending, 1=Accepted, 2=Rejected
        public DateTime? PasswordLastChanged { get; set; }
        public DateTime CreatedAt { get; set; }
    }

}

   
