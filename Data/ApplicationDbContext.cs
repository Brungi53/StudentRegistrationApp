using Microsoft.EntityFrameworkCore;
using StudentRegistrationApp.Models;
using static StudentRegistrationApp.Models.StudentAcademicViewModel;

namespace StudentRegistrationApp.Data
{
    public class ApplicationDbContext : DbContext
    {
        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
            : base(options)
        {
        }

    
        public DbSet<StudentRegistrationModel> Students { get; set; }
        public DbSet<EducationDetailModel> EducationDetails { get; set; }
        public DbSet<WorkExperienceModel> WorkExperiences { get; set; }
        public DbSet<StudentAttendance> Attendances { get; set; }
        public DbSet<StudentAccount> StudentAccounts { get; set; }

        public DbSet<Subject> Subjects { get; set; }
        public DbSet<Semester> Semesters { get; set; }
       

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            modelBuilder.Entity<StudentRegistrationModel>().ToTable("Students");
        }

        public override int SaveChanges()
        {
            var entries = ChangeTracker
                .Entries()
                .Where(e => e.Entity is BaseEntity && (
                        e.State == EntityState.Added
                        || e.State == EntityState.Modified));

            foreach (var entityEntry in entries)
            {
                ((BaseEntity)entityEntry.Entity).UpdatedAt = DateTime.Now;

                if (entityEntry.State == EntityState.Added)
                {
                    ((BaseEntity)entityEntry.Entity).CreatedAt = DateTime.Now;
                }
            }

            return base.SaveChanges();
        }
    }

}