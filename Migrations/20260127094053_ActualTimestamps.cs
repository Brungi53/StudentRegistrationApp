using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StudentRegistrationApp.Migrations
{
    /// <inheritdoc />
    public partial class ActualTimestamps : Migration
    {
      
        
            protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Adding to Semesters
            migrationBuilder.AddColumn<DateTime>(name: "CreatedAt", table: "StudentAcademics", type: "datetime2", nullable: false, defaultValueSql: "GETDATE()");
            migrationBuilder.AddColumn<DateTime>(name: "UpdatedAt", table: "StudentAcademics", type: "datetime2", nullable: false, defaultValueSql: "GETDATE()");

       
        
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
