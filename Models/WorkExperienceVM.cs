

using System.Collections.Generic;

namespace StudentRegistrationApp.Models
{
    public class WorkExperienceVM
    {
        public int StudentId { get; set; }
        public string StudentName { get; set; }
        public List<WorkExperienceModel> WorkExperiences { get; set; } = new List<WorkExperienceModel>();
        public WorkExperienceModel NewExperience { get; set; } = new WorkExperienceModel();
    }
}

