using Core.Contexts;
using Core.Interfaces;
using Core.Models;
using Core.Repositories;
using Core.ViewModels;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace Core.Services
{
    

    public class CourseService : ICourseService
    {
        private readonly ICourseRepository _courseRepository;
        private readonly ICourseEnrollmentRepository _courseEnrollmentRepository;
        private readonly ICoachRepository _coachRepository;
        private readonly IUserRepository<User> _userRepository;
        private readonly ISpecialtyRepository _specialtyRepository;

        public CourseService(ICourseRepository courseRepository, ICourseEnrollmentRepository courseEnrollmentRepository, ICoachRepository coachRepository, ISpecialtyRepository specialtyRepository, IUserRepository<User> userRepository)
        {
            _courseRepository = courseRepository;
            _courseEnrollmentRepository = courseEnrollmentRepository;
            _coachRepository = coachRepository;
            _specialtyRepository = specialtyRepository;
            _userRepository = userRepository;
        }

        // Get all courses
        public async Task<IEnumerable<CourseViewModel>> GetAllAsync()
        {
            return await _courseRepository.GetAllAsync();
        }

        public Task<List<CourseRegisteredStudentViewModel>> GetRegistrationRosterAsync(int courseId) =>
            _courseRepository.GetRegistrationRosterAsync(courseId);

        // Get a course by ID
        public async Task<Course> GetAsync(int courseId)
        {
            var course = await _courseRepository.GetAsync(courseId);
            if (course == null)
            {
                throw new KeyNotFoundException($"Course with ID {courseId} not found.");
            }
            return course;
        }

        // Add a new course
        
        public async Task<bool> AddAsync(string title, string? description, string courseType, string? privateSchedulingMode, int? maxCapacity, int? sessionCount, decimal? hourlyCost, decimal? sessionCost, bool isActive, int coachId, int specialtyId, User user)
        {
            ValidatePrivateSchedulingMode(courseType, privateSchedulingMode);
            ValidateStaffManagedPrivateSessionCount(courseType, privateSchedulingMode, sessionCount);
            // Validate inputs
            //if (string.IsNullOrWhiteSpace(title))
            //{
            //    throw new ArgumentException("Title cannot be null or empty.", nameof(title));
            //}

            //if (hourlyCost <= 0)
            //{
            //    throw new ArgumentException("Hourly cost must be greater than zero.", nameof(hourlyCost));
            //}

            //if(courseType == "Private")
            //    maxCapatcity = 0;

            //Check for Coach/Specialty exists in course table)
            // Uncomment if needed
            // var coachExists = await _courseRepository.GetByCoachAsync(coachId, true);
            //if (coachExists !=  null)
            //{
            //    throw new Exception("The coach already has active course in system.");
            //}

            // Create a new course instance

            //Retrieve the coach entity

            Coach? coach = null;

            //if (courseType == "Private")
            
            //{
                coach = await _coachRepository.GetAsync(coachId);
                if (coach == null)
                {
                    throw new Exception("No coach is added.");
                }
            //}
            


            //Retrieve the coach entity
            var specialty = await _specialtyRepository.GetAsync(specialtyId);
            if (specialty == null)
            {
                throw new Exception("No specialty is added.");
            }

           

            var course = new Course
            {
                Title = title,
                Description = description,
                CourseType = courseType,
                PrivateSchedulingMode = string.Equals(courseType, "Private", StringComparison.OrdinalIgnoreCase) ? privateSchedulingMode : null,
                MaxCapacity = maxCapacity,
                SessionCount = sessionCount,
                HourlyCost = hourlyCost,
                SessionCost = sessionCost,
                IsActive = isActive,
                CourseStatus = isActive ? "Active" : "Inactive",
                Coach = coach,
                Specialty = specialty,
                //CoachID = coachId,
                CreatedBy = user.Id,
                //CreatedByUser = createdByUser,
                CreatedDate = DateTime.UtcNow
            };

            
            // Add the course to the repository
            try
            {
                return await _courseRepository.AddAsync(course);
            }
            catch (Exception)
            {
                throw new Exception("No course is added.");
            }
            
        }


        // Update an existing course
        public async Task<bool> UpdateAsync(int courseId, string title, string? description, string courseType, string? privateSchedulingMode, int? maxCapatcity, int? sessionCount, decimal hourlyCost, decimal? sessionCost, bool isActive, User user/*, int userId, int updatedBy*/)
        {
            ValidatePrivateSchedulingMode(courseType, privateSchedulingMode);
            ValidateStaffManagedPrivateSessionCount(courseType, privateSchedulingMode, sessionCount);
            // Validate inputs
            if (string.IsNullOrWhiteSpace(title))
            {
                throw new ArgumentException("Title cannot be null or empty.", nameof(title));
            }

            if (hourlyCost < 0)
            {
                throw new ArgumentException("Hourly cost cannot be negative.", nameof(hourlyCost));
            }

            if (sessionCost != null && sessionCost < 0)
            {
                throw new ArgumentException("Session cost cannot be negative.", nameof(sessionCost));
            }

            if (courseType == "Private")
                maxCapatcity = null;

            // Fetch the existing course
            var existingCourse = await _courseRepository.GetAsync(courseId);
            if (existingCourse == null)
            {
                throw new KeyNotFoundException($"Course with ID {courseId} not found.");
            }

            var maxCapacityChanged = existingCourse.MaxCapacity != maxCapatcity;

            if (string.Equals(courseType, "Group", StringComparison.OrdinalIgnoreCase)
                && maxCapacityChanged
                && maxCapatcity.HasValue)
            {
                var registeredEnrollments = await _courseEnrollmentRepository
                    .GetEnrollmentsByCourseAsync(courseId, "Registered");
                var confirmedEnrollments = await _courseEnrollmentRepository
                    .GetEnrollmentsByCourseAsync(courseId, "Confirmed");
                var registeredStudentCount = registeredEnrollments
                    .Concat(confirmedEnrollments)
                    .Where(enrollment => enrollment.ChildID.HasValue)
                    .Select(enrollment => enrollment.ChildID!.Value)
                    .Distinct()
                    .Count();

                isActive = registeredStudentCount < maxCapatcity.Value;
            }

            // Check if the Coach ID is valid (Optional: If repository has a method for coach validation)
            // Uncomment if needed
            // var coachExists = await _courseRepository.CheckIfCoachExistsAsync(coachId);
            // if (!coachExists)
            // {
            //     throw new ArgumentException($"No coach found with ID {coachId}.", nameof(coachId));
            // }

            // Update the course properties
            existingCourse.Title = title;
            existingCourse.Description = description;
            existingCourse.CourseType = courseType;
            existingCourse.PrivateSchedulingMode = string.Equals(courseType, "Private", StringComparison.OrdinalIgnoreCase) ? privateSchedulingMode : null;
            existingCourse.MaxCapacity = maxCapatcity;
            existingCourse.SessionCount = sessionCount;
            existingCourse.HourlyCost = hourlyCost;
            existingCourse.SessionCost = sessionCost;
            if (existingCourse.CourseType == "Group" && existingCourse.CourseStatus == "Completed")
                return false;

            existingCourse.IsActive = isActive;
            existingCourse.CourseStatus = isActive ? "Active" : "Inactive";
           // existingCourse.UserID = userId;
            existingCourse.UpdatedBy = user.Id;
            existingCourse.UpdatedDate = DateTime.UtcNow;

            // Save changes to the repository
            return await _courseRepository.UpdateAsync(existingCourse);
        }

        private static void ValidatePrivateSchedulingMode(string courseType, string? mode)
        {
            if (string.Equals(courseType, "Private", StringComparison.OrdinalIgnoreCase)
                && mode is not ("Staff" or "Coach"))
                throw new ArgumentException("Please choose whether Staff or Coach will schedule this Private course.");
        }

        private static void ValidateStaffManagedPrivateSessionCount(
            string courseType,
            string? mode,
            int? sessionCount)
        {
            if (string.Equals(courseType, "Private", StringComparison.OrdinalIgnoreCase)
                && mode == "Staff"
                && !sessionCount.HasValue)
            {
                throw new ArgumentException("Session Count is required when Staff schedules a Private course.");
            }
        }

        // Delete a course by ID
        public async Task<bool> RemoveAsync(int courseId)
        {
            var course = await _courseRepository.GetAsync(courseId);
            if (course == null)
            {
                throw new KeyNotFoundException($"Course with ID {courseId} not found.");
            }

            return await _courseRepository.DeleteAsync(course);
        }

        // Get active courses
        public async Task<IEnumerable<Course>> GetActiveCoursesAsync()
        {
            return await _courseRepository.GetActiveCoursesAsync();
        }

     

        public async Task<IEnumerable<Course>> GetActiveGroupCoursesAsync()
        {
            return await _courseRepository.GetActiveGroupCoursesAsync();
        }

        public async Task<IEnumerable<Course>> GetActiveGroupCoursesAsync(AppDbContext dbContext, CancellationToken cancellationToken)
        {
            return await _courseRepository.GetActiveGroupCoursesAsync(dbContext, cancellationToken);
        }


        public async Task<IEnumerable<Course>> GetActiveCoursesBySpecialtyAsync(int specialtyId)
        {
            return await _courseRepository.GetActiveCoursesBySpecialtyAsync(specialtyId);
        }

        public async Task<IEnumerable<Course>> GetActiveCourseByCoachBySpecialtyAsync(int coachId, int specialtyId)
        {
            return await _courseRepository.GetActiveCourseByCoachBySpecialtyAsync(coachId, specialtyId);
        }

        public async Task<IEnumerable<Course>> GetCoursesByCoachAsync(int coachId)
        {
            return await _courseRepository.GetCoursesByCoachAsync(coachId);
        }


    }
}





