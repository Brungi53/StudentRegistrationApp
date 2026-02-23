
using StudentRegistrationApp.Models;

public class WorkExperienceModel
{
    public int Id { get; set; }
    public int StudentId { get; set; }

    public string Company { get; set; }
    public string Position { get; set; }

    public DateTime StartDate { get; set; }
    public DateTime? EndDate { get; set; }

    public StudentRegistrationModel Student { get; set; }
}