using System.Linq;
using System.Threading.Tasks;
using EVServiceCenter.Infrastructure.Configurations;
using EVServiceCenter.Domain.Entities;
using EVServiceCenter.Domain.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace EVServiceCenter.Infrastructure.Repositories
{
    public class MaintenanceChecklistRepository : IMaintenanceChecklistRepository
    {
        private readonly EVDbContext _db;
        public MaintenanceChecklistRepository(EVDbContext db) { _db = db; }

        public async Task<MaintenanceChecklist?> GetByBookingIdAsync(int bookingId)
        {
            return await _db.MaintenanceChecklists
                .Include(c => c.MaintenanceChecklistResults)
                    .ThenInclude(r => r.Part)
                .FirstOrDefaultAsync(c => c.BookingId == bookingId);
        }

        public async Task<MaintenanceChecklist> CreateAsync(MaintenanceChecklist checklist)
        {
            _db.MaintenanceChecklists.Add(checklist);
            await _db.SaveChangesAsync();
            return checklist;
        }

        public async Task<MaintenanceChecklist> UpdateAsync(MaintenanceChecklist checklist)
        {
            _db.MaintenanceChecklists.Update(checklist);
            await _db.SaveChangesAsync();
            return checklist;
        }
    }
}


