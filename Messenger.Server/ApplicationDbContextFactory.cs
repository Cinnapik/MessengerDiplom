using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Messenger.Data;

namespace Messenger.Server
{
    public class ApplicationDbContextFactory : IDesignTimeDbContextFactory<ApplicationDbContext>
    {
        public ApplicationDbContext CreateDbContext(string[] args)
        {
            var optionsBuilder = new DbContextOptionsBuilder<ApplicationDbContext>();
            
            // Используем строку подключения для разработки
            var connectionString = "Server=(localdb)\\mssqllocaldb;Database=MessengerDb;Trusted_Connection=True;MultipleActiveResultSets=true";
            
            optionsBuilder.UseSqlServer(connectionString);
            
            return new ApplicationDbContext(optionsBuilder.Options);
        }
    }
}