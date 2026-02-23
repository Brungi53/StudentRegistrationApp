namespace StudentRegistrationApp.Models
{
    /// <summary>
    /// Matches the payload for the PostLogin action
    /// </summary>
    public class LoginRequest
    {
        public string FullName { get; set; }
        public string Mobile { get; set; }
        public string Email { get; set; }
        public string Password { get; set; }
        public string CaptchaInput { get; set; }
    }

   
    public class OtpRequest
    {
        public string Email { get; set; }
    }

   
    public class UpdatePasswordRequest
    {
        public string Email { get; set; }
        public string NewPassword { get; set; }
    }
}