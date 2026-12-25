using Core.Interfaces;
using Core.Models;
using Core.Contexts;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Core.ViewModels;

namespace Core.Repositories
{
    public class CourseRepository: ICourseRepository
    {
        private readonly AppDbContext _context;

        public CourseRepository(AppDbContext context)
        {
            _context = context;
        }

        // Get all courses
        //public async Task<IEnumerable<Course>> GetAllAsync()
        //{
        //    try
        //    {
        //        return await _context.Courses
        //        .Include(c => c.Coach)
        //        .Include(c => c.CreatedByUser)
        //        .Include(c => c.Specialty)
        //        .ToListAsync();

        //        //return await _context.Courses.ToListAsync();
        //    }
        //    catch (Exception)
        //    {
        //        return null;
        //    }
        //}

        public async Task<IEnumerable<CourseViewModel>> GetAllAsync()
        {
            var registrations = CourseListRegistrations();

            return await _context.Courses
                .Include(c => c.Coach)
                .Include(c => c.Specialty)
                .Select(c => new CourseViewModel
                {
                    CourseID = c.CourseID,
                    SpecialtyID = c.SpecialtyID,
                    CoachID = c.CoachID,
                    SpecialtyName = c.Specialty.Title,
                    //CoachName = c.Coach.Name,
                    CoachName = c.Coach != null ? c.Coach.Name : "",
                    Title = c.Title,
                    Description = c.Description,
                    CourseType = c.CourseType,
                    PrivateSchedulingMode = c.PrivateSchedulingMode,
                    MaxCapacity = c.MaxCapacity,
                    SessionCount = c.SessionCount,

                    HourlyCost = c.HourlyCost,
                    SessionCost = c.SessionCost,
                    RegisteredChildrenCount = registrations
                        .Where(e => e.CourseID == c.CourseID)
                        .GroupBy(e => e.CourseID)
                        .Select(group => (int?)group.Select(e => e.ChildID).Distinct().Count())
                        .FirstOrDefault() ?? 0,
                    IsActive = c.IsActive,
                    CourseStatus = c.CourseStatus
                })
                .OrderBy(c => c.CourseType)
                .ThenBy(c => c.SpecialtyName)
                .ThenBy(c => c.CoachName)
                .ToListAsync();
           
           
        }


       




        public async Task<List<CourseRegisteredStudentViewModel>> GetRegistrationRosterAsync(int courseId)
        {
            var registrations = await CourseListRegistrations()
                .Where(e => e.CourseID == courseId)
                .Select(e => new CourseRegisteredStudentViewModel
                {
                    ChildID = e.ChildID!.Value,
                    Name = e.Child.Name,
                    Status = e.Status
                })
                .ToListAsync();

            return registrations
                .GroupBy(student => student.ChildID)
                .Select(group => group.OrderByDescending(student => student.Status == "Confirmed")
                    .ThenByDescending(student => student.Status == "Registered")
                    .First())
                .OrderBy(student => student.Name)
                .ToList();
        }

        private IQueryable<CourseEnrollment> CourseListRegistrations() => _context.CourseEnrollments
            .Where(e => e.ChildID != null && e.EnrollmentID_Ref == null && e.ScheduledAt == null &&
                (e.Status == "Registered" || e.Status == "Confirmed" || e.Status == "Completed"));

        // Get a course by ID
        public async Task<Course> GetAsync(int courseId)
        {
            return await _context.Courses
                .Include(c => c.Coach)
                .ThenInclude(coach => coach.User)
                .Include(c => c.CreatedByUser)
                //.Include(c => c.UpdatedByUser)
                .FirstOrDefaultAsync(c => c.CourseID == courseId);
        }


        


        public async Task<Course> GetByCoachAsync(int coachId, bool isActive)
        {
            return await _context.Courses
                .Include(c => c.Coach)
                .Include(c => c.CreatedByUser)
                //.Include(c => c.UpdatedByUser)
                .Where(c => c.CoachID == coachId && c.IsActive == isActive)
                .FirstOrDefaultAsync();
        }



        // Add a new course
        public async Task<bool> AddAsync(Course entity)
        {
           

            try
            {
                if (entity == null)
                    throw new ArgumentNullException(nameof(entity));
                if(entity.Coach !=null)
                    _context.Entry(entity.Coach).State = EntityState.Unchanged;
                //_context.ChangeTracker.Clear();  // Clears EF's tracking cache, this prevents EF Core from modifying CoachID unexpectedly
                await _context.Courses.AddAsync(entity);
                await _context.SaveChangesAsync();
                return true;
            }
            catch (Exception)
            {
                return false; // Return failure in case of an exception
            }
        }

        // Update an existing course
        public async Task<bool> UpdateAsync(Course entity)
        {
            try
            {
                if (entity == null)
                    throw new ArgumentNullException(nameof(entity));

                _context.Courses.Update(entity);
                await _context.SaveChangesAsync();
                return true;
            }
            catch (Exception)
            {
                return false; // Return failure in case of an exception
            }

        }

        // Delete a course by ID
        public async Task<bool> DeleteAsync(Course entity)
        {
            try
            {
                if (entity == null)
                    throw new ArgumentNullException(nameof(entity));

                _context.Courses.Remove(entity);
                await _context.SaveChangesAsync();
                return true;
            }
            catch (Exception)
            {
                return false; // Return failure in case of an exception
            }
        }

        // Get active courses
        public async Task<IEnumerable<Course>> GetActiveCoursesAsync()
        {
            return await _context.Courses
                .Where(c => c.IsActive == true)
                .Include(c => c.Coach)
                .ToListAsync();
        }

        public async Task<IEnumerable<Course>> GetActiveGroupCoursesAsync()
        {
            return await _context.Courses
                .Where(c => c.IsActive == true && c.CourseType == "Group")
                .Include(c => c.Coach)
                .ToListAsync();
        }


        public async Task<IEnumerable<Course>> GetActiveGroupCoursesAsync(AppDbContext dbContext, CancellationToken cancellationToken)
        {
            return await dbContext.Courses
                .Where(c => c.IsActive == true && c.CourseType == "Group")
                .Include(c => c.Coach)
                .ToListAsync(cancellationToken);
        }




        public async Task<IEnumerable<Course>> GetActiveCoursesBySpecialtyAsync(int specialtyId)
        {
            //return await _context.Courses
            //    .Include(c => c.Coach)
            //    .Where(c => c.Coach.SpecialtyID == specialtyId && c.IsActive == true)  // ✅ Filter by Specialty
            //    .ToListAsync();
            return await CoursesOpenForRegistration()
                .Where(c => c.SpecialtyID == specialtyId)
                .ToListAsync();
        }

        public Task<bool> CanAcceptRegistrationsAsync(int courseId) =>
            CoursesOpenForRegistration().AnyAsync(course => course.CourseID == courseId);

        // Use IsActive for both the Staff course picker and registration submissions.
        // Completing a Group course sets IsActive to false.
        private IQueryable<Course> CoursesOpenForRegistration() => _context.Courses
            .Where(course => course.IsActive);


        public async Task<IEnumerable<Course>> GetActiveCourseByCoachBySpecialtyAsync(int coachId, int specialId)
        {
            return await _context.Courses
               .Include(c => c.Coach)
               .Include(c => c.Specialty)
               .Where(c => c.CoachID == coachId && c.SpecialtyID == specialId && c.IsActive == true)  // Only active courses are shown to Coaches.
               .ToListAsync();
        }

        public async Task<IEnumerable<Course>> GetCoursesByCoachAsync(int coachId)
        {
            return await _context.Courses
               .Include(c => c.Coach)
               .Where(c => c.CoachID == coachId) 
               .ToListAsync();
        }




    }
}
