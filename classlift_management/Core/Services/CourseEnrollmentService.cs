using Core.Contexts;
using Core.DTOs;
using Core.DTOs.Report;
using Core.Interfaces;
using Core.Models;
using Core.Repositories;
using Core.ViewModels;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace Core.Services
{
    public class CourseEnrollmentService : ICourseEnrollmentService
    {
        private readonly ICourseEnrollmentRepository _enrollmentRepository;
        private readonly ICourseRepository _courseRepository;
        private readonly IChildRepository _childRepository;
        private readonly ICoachRepository _coachRepository;

        public CourseEnrollmentService(ICourseEnrollmentRepository enrollmentRepository, ICourseRepository courseRepository, IChildRepository childRepository, ICoachRepository coachRepository)
        {
            _enrollmentRepository = enrollmentRepository;
            _courseRepository = courseRepository;
            _childRepository = childRepository;
            _coachRepository = coachRepository;
        }

        // Get a enrollment by ID
        public async Task<CourseEnrollment> GetAsync(int enrollmentId)
        {
            var enrollment = await _enrollmentRepository.GetAsync(enrollmentId);
            if (enrollment == null)
            {
                throw new KeyNotFoundException($"Enrollment with ID {enrollmentId} not found.");
            }
            return enrollment;
        }

        public Task<bool> UpdateSchedulePreferenceAsync(
            int childId,
            int courseId,
            string? preference,
            CancellationToken cancellationToken = default) =>
            _enrollmentRepository.UpdateSchedulePreferenceAsync(
                childId,
                courseId,
                preference,
                DateTime.UtcNow,
                cancellationToken);

      


        public async Task<bool> RemoveAsync(int enrollmentId)
        {
            try 
            {
                return await _enrollmentRepository.RemoveAsync(enrollmentId);
            }
            catch(Exception ex)
            {
                throw new Exception(ex.Message, ex.InnerException);
            }
            
            
        }

        public async Task<StaffManagedPrivateSessionDeleteResult> DeleteStaffManagedPrivateSessionAsync(
            int enrollmentId,
            string? staffNote = null)
        {
            var session = await _enrollmentRepository.GetAsync(enrollmentId);
            if (session == null
                || !session.EnrollmentID_Ref.HasValue
                || !string.Equals(session.Course.CourseType, "Private", StringComparison.OrdinalIgnoreCase)
                || !string.Equals(session.Course.PrivateSchedulingMode, "Staff", StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException("The selected session is not a Staff-managed Private-course session.");
            }

            var rootRegistration = await _enrollmentRepository.GetAsync(session.EnrollmentID_Ref.Value);
            if (rootRegistration == null
                || rootRegistration.EnrollmentID_Ref.HasValue
                || rootRegistration.CourseID != session.CourseID
                || rootRegistration.ChildID != session.ChildID)
            {
                throw new InvalidOperationException("The session's root registration is invalid.");
            }

            if (string.Equals(rootRegistration.Status, "Registered", StringComparison.Ordinal))
            {
                if (!await _enrollmentRepository.RemoveAsync(session.EnrollmentID))
                    throw new InvalidOperationException("The session could not be deleted.");

                return StaffManagedPrivateSessionDeleteResult.HardDeleted;
            }

            if (!string.Equals(rootRegistration.Status, "Confirmed", StringComparison.Ordinal))
                throw new InvalidOperationException("Only Registered or Confirmed Private-course registrations can delete a session.");

            session.Status = "Deleted";
            session.StaffNote = staffNote?.Trim();
            session.UpdatedDate = DateTime.UtcNow;
            if (!await _enrollmentRepository.UpdateAsync(session))
                throw new InvalidOperationException("The session could not be marked as deleted.");

            return StaffManagedPrivateSessionDeleteResult.MarkedDeleted;
        }


        

       



        public async Task<bool> IsChildEnrolledInCourse(int childId, int courseId)
        {
            var enrollments1 = await _enrollmentRepository.GetRootEnrollmentsByChildAsync(childId, "Registered");
            var enrollments2 = await _enrollmentRepository.GetRootEnrollmentsByChildAsync(childId, "Confirmed");
            return enrollments1.Any(e => e.CourseID == courseId) || enrollments2.Any(e => e.CourseID == courseId);
        }


        public async Task<bool> IsChildEnrolledInCourseSession(int childId, int enrollmentId_Ref)
        {
            var enrollments = await _enrollmentRepository.GetEnrollmentsByChildAsync(childId);
            return enrollments.Any(e => e.EnrollmentID_Ref == enrollmentId_Ref && e.Status != "Deleted");
        }

        private async Task<int> GetRegisteredStudentCountAsync(int courseId)
        {
            var registeredEnrollments = await _enrollmentRepository
                .GetEnrollmentsByCourseAsync(courseId, "Registered");
            var confirmedEnrollments = await _enrollmentRepository
                .GetEnrollmentsByCourseAsync(courseId, "Confirmed");

            return registeredEnrollments
                .Concat(confirmedEnrollments)
                .Select(e => e.ChildID)
                .Distinct()
                .Count();
        }

        private async Task EnsureGroupCourseSessionsAreReadyForRegistrationAsync(Course course)
        {
            if (!string.Equals(course.CourseType, "Group", StringComparison.OrdinalIgnoreCase))
                return;

            if (!course.SessionCount.HasValue)
                throw new InvalidOperationException(
                    "This Group course does not have a Session Count. Please update the course before adding a participant.");

            var openSessions = await _enrollmentRepository
                .GetSessionsByCourseAsync(course.CourseID, "Open");
            var completedSessions = await _enrollmentRepository
                .GetSessionsByCourseAsync(course.CourseID, "Completed");
            var configuredSessionCount = openSessions.Count() + completedSessions.Count();

            if (configuredSessionCount < course.SessionCount.Value)
            {
                // A partially configured Group course may accept a mid-course
                // registration when at least one session has already completed.
                if (completedSessions.Any())
                    return;

                throw new InvalidOperationException(
                    $"Please finish setting up all course sessions before adding a participant. " +
                    $"This course requires {course.SessionCount.Value} sessions, but only {configuredSessionCount} Open or Completed sessions are configured. " +
                    "A registration may be added after the course has started.");
            }

            if (configuredSessionCount > course.SessionCount.Value)
            {
                throw new InvalidOperationException(
                    $"This course has inconsistent session data and cannot accept registrations. " +
                    $"It requires {course.SessionCount.Value} sessions, but {configuredSessionCount} Open or Completed sessions are configured.");
            }
        }



        //Register course to child
        public async Task<int> AddRegisteredEnrollmentAsync(int childId, int courseId, decimal scheduledHours, string status, User user)
        {
            if (childId <= 0 || courseId <= 0 || scheduledHours < 0)
                throw new ArgumentException("Invalid child, course, or hours.");

            // ✅ Retrieve Course and Child from the database
            var child = await _childRepository.GetAsync(childId);
            var course = await _courseRepository.GetAsync(courseId);

            if (child == null || course == null)
                throw new ArgumentException("Invalid child or course.");

            // A course can close after Staff loads the form. Check current availability before creating the enrollment.
            if (!await _courseRepository.CanAcceptRegistrationsAsync(courseId))
                throw new InvalidOperationException("This course is not open for registration.");

            // Validate the complete Group schedule before creating any registration data.
            await EnsureGroupCourseSessionsAreReadyForRegistrationAsync(course);

            if(await IsChildEnrolledInCourse(child.ChildID, courseId))
                throw new ArgumentException("This course has already been registered.");

            if (string.Equals(course.CourseType, "Group", StringComparison.OrdinalIgnoreCase)
                && course.MaxCapacity.HasValue)
            {
                var registeredStudentCount = await GetRegisteredStudentCountAsync(courseId);

                if (registeredStudentCount >= course.MaxCapacity.Value)
                    throw new ArgumentException("The course is full.");
            }


            try
            {
                var enrollment = new CourseEnrollment
                {
                    //ChildID = childId,
                    CourseID = courseId,
                    ScheduledHours = scheduledHours,
                    Child = child,
                    Course = course,
                    CreatedBy = user.Id,
                    CreatedDate = DateTime.UtcNow,
                    Status = status
                };

                if (!await _enrollmentRepository.AddAsync(enrollment))
                    throw new InvalidOperationException("The course registration could not be added.");

                return enrollment.EnrollmentID;
            }
            catch (Exception ex)
            {
                throw new Exception(ex.Message, ex.InnerException);
            }
           
        }
       
        //Unregister course to child
        public async Task<bool> RemoveRegisteredEnrollmentAsync(int enrollmentId)
        {
            //Enrollment removal is only allowed for courses that have not started.
            var enrollment = await _enrollmentRepository.GetAsync(enrollmentId);
            var childId = enrollment.ChildID;
            var courseId = enrollment.CourseID;
            var course_enrollment = await _enrollmentRepository.GetEnrollmentsByCourseAsync(courseId);
            if (course_enrollment.Any())
            {
                foreach (var e in course_enrollment)
                {
                    if (e.ChildID == childId && (e.Status == "Scheduled" || e.Status == "Completed" || e.Status =="RequestToReschedule" || e.Status == "RequestToLeave" || e.Status =="OnLeave" ))
                        throw new Exception("This registration cannot be removed because the child has scheduled sessions in this course. Please cancel all sessions before removing the registration.");
                }

                foreach (var e in course_enrollment)  // Remove all scheduled sessions for the child in this course that has not been confirmed yet
                {
                    if (e.ChildID == childId && (e.Status == "Registered"||e.Status =="Canceled"))
                        await _enrollmentRepository.RemoveAsync(e.EnrollmentID);
                }

            }
            var removed = await _enrollmentRepository.RemoveAsync(enrollmentId);

            return removed;
        }



        //Register grouop course session to child

        /// <summary>
        /// Creates a participant-level copy of an existing Group-course master session during registration.
        /// EnrollmentID_Ref identifies the master session. The supplied status reflects whether the
        /// participant registration is still Registered or has already been Confirmed.
        /// </summary>
        public async Task<bool> AddGroupParticipantSessionCopyAsync(int childId, int courseId, DateTime? scheduledAt, decimal? scheduledHours, string? location, int enrollmentId_Ref, string status, User user)
        {
            //if (userId <= 0 || courseId <= 0 || scheduledHours < 0)
            //    throw new ArgumentException("Invalid child, course, or hours.");

            // ✅ Retrieve Course and Child from the database
            var child = await _childRepository.GetAsync(childId);
            var course = await _courseRepository.GetAsync(courseId);
            var sourceSession = await _enrollmentRepository.GetAsync(enrollmentId_Ref);

            if (child == null || course == null)
                throw new ArgumentException("Invalid child or course.");


            if (await IsChildEnrolledInCourseSession(child.ChildID, enrollmentId_Ref))
                throw new ArgumentException("This course session has already been registered.");


            try
            {
                var enrollment = new CourseEnrollment
                {
                    //ChildID = childId,
                    CourseID = courseId,
                    ScheduledHours = scheduledHours,
                    Child = child,
                    Course = course,
                    ScheduledAt = scheduledAt,
                    ScheduledLocalTime = sourceSession?.ScheduledLocalTime,
                    ScheduledTimeZoneId = sourceSession?.ScheduledTimeZoneId,
                    Location = location,
                    StaffNote = sourceSession?.StaffNote,
                    EnrollmentID_Ref = enrollmentId_Ref,
                    CreatedBy = user.Id,
                    CreatedDate = DateTime.UtcNow,
                    Status = status
                };

                return await _enrollmentRepository.AddAsync(enrollment);
            }
            catch (Exception ex)
            {
                throw new Exception(ex.Message, ex.InnerException);
            }

        }




        //

        //public async Task<IEnumerable<CourseEnrollment>> GetRegisteredEnrollmentsByChildAsync(int childId)
        //{
        //    return await _enrollmentRepository.GetEnrollmentsByChildAsync(childId, "Registered");
        //}

        //Get Upcoming course schedules
        public async Task<IEnumerable<CourseEnrollment>> GetUpcomingEnrollmentsByChildAsync(int childId)
        {
            return await _enrollmentRepository.GetUpcomingEnrollmentsByChildAsync(childId);
        }

        public async Task<IEnumerable<CourseEnrollment>> GetConfirmedRootEnrollmentsByChildAsync(int childId)
        {
            return await _enrollmentRepository.GetRootEnrollmentsByChildAsync(childId, "Confirmed");
        }



        public async Task<IEnumerable<CourseEnrollmentViewModel>> GetRegisteredEnrollmentsByChildAsync(int childId)
        {
            return await _enrollmentRepository.GetRegisteredEnrollmentsByChildAsync(childId);
        }



        public async Task<IEnumerable<CourseEnrollment>> GetFinishedEnrollmentsByChildAsync(int childId)
        {
            return await _enrollmentRepository.GetFinishedEnrollmentsByChildAsync(childId);
        }

        //public async Task<IEnumerable<Child>> GetRegisteredChildrenByCoachAsync(int coachId)
        //{
        //    var course_enrollments =  await _enrollmentRepository.GetEnrollmentsByCoachAsync(coachId, "Registered");

        //    return course_enrollments.Select(e => e.Child).ToList();

        //}

        public async Task<IEnumerable<CourseEnrollment>> GetScheduledEnrollmentsByCourseAsync(int courseId)
        {
            return await _enrollmentRepository.GetEnrollmentsByCourseAsync(courseId, "Scheduled");
        }

        public async Task<IEnumerable<CourseEnrollment>> GetRegisteredEnrollmentsByCourseAsync(int courseId)
        {
            return await _enrollmentRepository.GetEnrollmentsByCourseAsync(courseId, "Registered");
        }

        public async Task<IEnumerable<CourseEnrollment>> GetConfirmedEnrollmentsByCourseAsync(int courseId)
        {
            return await _enrollmentRepository.GetEnrollmentsByCourseAsync(courseId, "Confirmed");
        }

        //This is for Group Course (When Status is set to 'Open', means it is open for registration)
        public async Task<IEnumerable<CourseEnrollment>> GetOpenSessionsByCourseAsync(int courseId)
        {
           return await _enrollmentRepository.GetSessionsByCourseAsync(courseId, "Open");
        }

        //This is for Group Course (When Status is set to 'Closed', means it is closed for registration)
        public async Task<IEnumerable<CourseEnrollment>> GetClosedSessionsByCourseAsync(int courseId)
        {
            return await _enrollmentRepository.GetSessionsByCourseAsync(courseId, "Closed");
        }

        //This is for Group Course (When Status is set to 'Canceled', means it is canceled for unexpected reason)
        public async Task<IEnumerable<CourseEnrollment>> GetCanceledSessionsByCourseAsync(int courseId)
        {
            return await _enrollmentRepository.GetSessionsByCourseAsync(courseId, "Canceled");
        }

        //This is for Group Course (When Status is set to 'Completed', means it is completed)
        public async Task<IEnumerable<CourseEnrollment>> GetCompletedSessionsByCourseAsync(int courseId)
        {
            return await _enrollmentRepository.GetSessionsByCourseAsync(courseId, "Completed");
        }

        public async Task<IEnumerable<CourseEnrollment>> GetAllPastSessionsByCourseAsync(int courseId)
        {
            return await _enrollmentRepository.GetAllPastSessionsByCourseAsync(courseId);
        }

        public async Task<IEnumerable<CourseEnrollment>> GetAllUpcomingSessionsByCourseAsync(int courseId)
        {
            return await _enrollmentRepository.GetAllUpcomingSessionsByCourseAsync(courseId);
        }

        public async Task<List<int?>> GetRegisteredUpcomingSessionsByCourseAsync(int courseId)
        {
            return await _enrollmentRepository.GetRegisteredUpcomingSessionsByCourseAsync(courseId);
        }

        public async Task<IReadOnlyList<CourseScheduleNotificationRecipient>>
            GetScheduleNotificationRecipientsAsync(int masterSessionId) =>
            await _enrollmentRepository.GetScheduleNotificationRecipientsAsync(masterSessionId);

        public async Task<CourseScheduleNotificationRecipient?>
            GetPrivateRegistrationNotificationRecipientAsync(int rootEnrollmentId) =>
            await _enrollmentRepository.GetPrivateRegistrationNotificationRecipientAsync(rootEnrollmentId);

        //Get Registered children for a course
        public async Task<IEnumerable<Core.ViewModels.ChildViewModel>> GetRegisterationByCourseAsync(int courseId)
        {
            //var course_enrollments = await _enrollmentRepository.GetEnrollmentsByCourseAsync(courseId, "Registered");



            //var childTasks = course_enrollments.Select(async e => new ChildViewModel
            //{
            //    EnrollmentID = e.EnrollmentID,
            //    ChildID = e.Child.ChildID,
            //    Name = e.Child.Name,
            //    Gender = e.Child.Gender,
            //    City = e.Child.City.Name,
            //    BirthDate = e.Child.BirthDate,
            //    RegisteredDate = e.CreatedDate, // Ensure CreatedDate maps to RegisteredDate
            //    Scheduled = (await _enrollmentRepository.GetEnrollmentsByCourseChildAsync(e.CourseID, (int)e.ChildID, "Scheduled")).Count(),
            //    RequestToReschedule = (await _enrollmentRepository.GetEnrollmentsByCourseChildAsync(e.CourseID, (int)e.ChildID, "RequestToReschedule")).Count(),
            //    Completed = (await _enrollmentRepository.GetEnrollmentsByCourseChildAsync(e.CourseID, (int)e.ChildID, "Completed")).Count()
            //}).ToList();

            //var children = (await Task.WhenAll(childTasks)).ToList();

            //return children;

            var course_enrollments = await _enrollmentRepository.GetEnrollmentsByCourseAsync(courseId, "Confirmed");

            var children = new List<ChildViewModel>();

            foreach (var e in course_enrollments)
            {
                var isPrivateRegistration = string.Equals(
                    e.Course.CourseType,
                    "Private",
                    StringComparison.OrdinalIgnoreCase);

                async Task<IEnumerable<CourseEnrollment>> GetSessionsAsync(string status) =>
                    isPrivateRegistration
                        ? await _enrollmentRepository.GetSessionsByRootEnrollmentAsync(e.EnrollmentID, status)
                        : await _enrollmentRepository.GetEnrollmentsByCourseChildAsync(
                            e.CourseID,
                            (int)e.ChildID,
                            status);

                var scheduled = await GetSessionsAsync("Scheduled");
                var requestToReschedule = await GetSessionsAsync("RequestToReschedule");
                var requestToLeave = await GetSessionsAsync("RequestToLeave");
                var onLeave = await GetSessionsAsync("OnLeave");
                var canceled = await GetSessionsAsync("Canceled");
                var completed = await GetSessionsAsync("Completed");
                var deleted = await GetSessionsAsync("Deleted");

                children.Add(new ChildViewModel
                {
                    EnrollmentID = e.EnrollmentID,
                    ChildID = e.Child.ChildID,
                    Name = e.Child.Name,
                    Gender = e.Child.Gender,
                    City = e.Child.City.Name,
                    BirthDate = e.Child.BirthDate,
                    RegisteredDate = e.CreatedDate,
                    Scheduled = scheduled.Count(),
                    Leave = requestToLeave.Count() + onLeave.Count(),
                    Canceled = canceled.Count(),
                    RequestToReschedule = requestToReschedule.Count(),
                    Deleted = deleted.Count(),
                    Completed = completed.Count()
                });
            }

            return children;

        }

        /// <summary>
        /// Adds a complete series of Coach-scheduled sessions for a Coach-managed Private course.
        /// The repository validates Coach time conflicts and saves the series atomically.
        /// </summary>
        public async Task<IReadOnlyList<int>> AddCoachManagedPrivateSessionSeriesAsync(
            int childId,
            int courseId,
            IReadOnlyList<ScheduleTiming> timings,
            decimal scheduledHours,
            string location,
            int coachId,
            int enrollmentIdRef)
        {
            if (timings.Count == 0 || scheduledHours <= 0 || string.IsNullOrWhiteSpace(location))
                throw new ArgumentException("At least one session, scheduled hours, and location are required.");

            var child = await _childRepository.GetAsync(childId);
            var coach = await _coachRepository.GetAsync(coachId);
            var course = await _courseRepository.GetAsync(courseId);
            var root = await _enrollmentRepository.GetAsync(enrollmentIdRef);
            if (child == null || coach == null || course == null || root == null
                || course.CoachID != coachId
                || course.PrivateSchedulingMode is not "Coach"
                || root.EnrollmentID_Ref != null || root.ChildID != childId || root.CourseID != courseId
                || root.Status is not ("Registered" or "Confirmed"))
                throw new ArgumentException("The selected course registration is invalid or no longer active.");

            if (course.SessionCount.HasValue)
            {
                var existingCount = await _enrollmentRepository
                    .GetCountedSessionCountByRootEnrollmentAsync(enrollmentIdRef);
                if (existingCount + timings.Count > course.SessionCount.Value)
                    throw new InvalidOperationException("The maximum number of sessions for this course has been reached.");
            }

            var sessions = timings.Select(timing => new CourseEnrollment
            {
                ChildID = childId,
                CourseID = courseId,
                EnrollmentID_Ref = enrollmentIdRef,
                ScheduledAt = timing.ScheduledAtUtc,
                ScheduledLocalTime = timing.ScheduledLocalTime,
                ScheduledTimeZoneId = timing.TimeZoneId,
                ScheduledHours = scheduledHours,
                Location = location.Trim(),
                CreatedBy = coach.UserID,
                CreatedDate = DateTime.UtcNow,
                Status = "Scheduled"
            }).ToList();

            return await _enrollmentRepository.AddPrivateSessionSeriesAsync(sessions);
        }


        /// <summary>
        /// Adds one Group-course master session on behalf of Staff, including participant copies.
        /// Replacement-session workflows use this method. It delegates to the atomic Staff-managed
        /// Group series method, which checks the assigned Coach's schedule before saving anything.
        /// </summary>
        public async Task<int> AddSessionToGroupCourseAsync(int courseId, ScheduleTiming timing, decimal scheduledHours, string location, string staffNote, User user)
        {
            var ids = await AddStaffManagedGroupSessionSeriesAsync(
                courseId,
                new[] { timing },
                scheduledHours,
                location,
                staffNote,
                user);
            return ids.SingleOrDefault();
        }

        /// <summary>
        /// Adds a complete series of Staff-scheduled Group-course master sessions and participant copies.
        /// The repository validates the assigned Coach's time conflicts and saves the series atomically.
        /// </summary>
        public async Task<IReadOnlyList<int>> AddStaffManagedGroupSessionSeriesAsync(
            int courseId,
            IReadOnlyList<ScheduleTiming> timings,
            decimal scheduledHours,
            string location,
            string staffNote,
            User user)
        {
            var course = await _courseRepository.GetAsync(courseId);
            if (course == null || !string.Equals(course.CourseType, "Group", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Invalid Group course.");
            if (timings.Count == 0 || scheduledHours <= 0 || string.IsNullOrWhiteSpace(location))
                throw new ArgumentException("At least one session, scheduled hours, and location are required.");

            var sessions = timings.Select(timing => new CourseEnrollment
            {
                CourseID = courseId,
                ScheduledAt = timing.ScheduledAtUtc,
                ScheduledLocalTime = timing.ScheduledLocalTime,
                ScheduledTimeZoneId = timing.TimeZoneId,
                ScheduledHours = scheduledHours,
                Location = location.Trim(),
                StaffNote = staffNote?.Trim(),
                CreatedBy = user.Id,
                CreatedDate = DateTime.UtcNow,
                Status = "Open"
            }).ToList();

            return await _enrollmentRepository.AddGroupSessionSeriesAsync(sessions, user);
        }

        /// <summary>
        /// Adds a complete series of Staff-scheduled sessions for one Staff-managed Private-course registration.
        /// Staff Note is stored on each session; Coach Note is not part of this Staff workflow.
        /// </summary>
        public async Task<IReadOnlyList<int>> AddStaffManagedPrivateSessionSeriesAsync(
            int childId,
            int courseId,
            int enrollmentIdRef,
            IReadOnlyList<ScheduleTiming> timings,
            decimal scheduledHours,
            string location,
            string staffNote,
            User user)
        {
            var child = await _childRepository.GetAsync(childId);
            var course = await _courseRepository.GetAsync(courseId);
            var root = await _enrollmentRepository.GetAsync(enrollmentIdRef);
            if (child == null || course == null || root == null
                || !string.Equals(course.CourseType, "Private", StringComparison.OrdinalIgnoreCase)
                || course.PrivateSchedulingMode is not "Staff"
                || root.EnrollmentID_Ref != null || root.ChildID != childId || root.CourseID != courseId
                || root.Status is not ("Registered" or "Confirmed"))
                throw new ArgumentException("The selected private-course registration is invalid or no longer active.");
            if (timings.Count == 0 || scheduledHours <= 0 || string.IsNullOrWhiteSpace(location))
                throw new ArgumentException("At least one session, scheduled hours, and location are required.");

            if (course.SessionCount.HasValue)
            {
                var existingCount = await _enrollmentRepository
                    .GetCountedSessionCountByRootEnrollmentAsync(enrollmentIdRef);
                if (existingCount + timings.Count > course.SessionCount.Value)
                    throw new InvalidOperationException("The requested series exceeds the remaining session count.");
            }

            var status = string.Equals(root.Status, "Confirmed", StringComparison.Ordinal)
                ? "Scheduled"
                : "Registered";
            var sessions = timings.Select(timing => new CourseEnrollment
            {
                ChildID = childId,
                CourseID = courseId,
                EnrollmentID_Ref = enrollmentIdRef,
                ScheduledAt = timing.ScheduledAtUtc,
                ScheduledLocalTime = timing.ScheduledLocalTime,
                ScheduledTimeZoneId = timing.TimeZoneId,
                ScheduledHours = scheduledHours,
                Location = location.Trim(),
                StaffNote = staffNote?.Trim(),
                CreatedBy = user.Id,
                CreatedDate = DateTime.UtcNow,
                Status = status
            }).ToList();

            return await _enrollmentRepository.AddPrivateSessionSeriesAsync(sessions);
        }



        public async Task<bool> UpdateSessionAsync(CourseEnrollment session)
        {
            var existingSession = await _enrollmentRepository.GetAsync(session.EnrollmentID);
            if (existingSession == null)
                throw new KeyNotFoundException("Session not found.");

            existingSession.Status = session.Status;
            existingSession.StaffNote = session.StaffNote;
            existingSession.ParentNote = session.ParentNote;
            existingSession.Location = session.Location;

            if (existingSession.ChildID == null)
                return await _enrollmentRepository.UpdateSessionAndChildStaffNotesAsync(existingSession);

            return await _enrollmentRepository.UpdateAsync(existingSession);
        }


        //Set Session status of children registration to be completed 
        public async Task UpdateChildCompletedSessionsAsync(int courseId)
        {
            await _enrollmentRepository.UpdateChildCompletedSessionsAsync(courseId);
        }


        public async Task UpdateChildCompletedSessionsAsync(AppDbContext dbContext, int courseId, CancellationToken cancellationToken)
        {
            await _enrollmentRepository.UpdateChildCompletedSessionsAsync(dbContext, courseId, cancellationToken);
        }

        // Automatically complete elapsed sessions for fixed-session private courses.
        public async Task UpdatePrivateCompletedSessionsAsync(AppDbContext dbContext, CancellationToken cancellationToken)
        {
            await _enrollmentRepository.UpdatePrivateCompletedSessionsAsync(dbContext, cancellationToken);
        }

        public async Task CancelUnconfirmedGroupRegistrationsAsync(AppDbContext dbContext, CancellationToken cancellationToken)
        {
            await _enrollmentRepository.CancelUnconfirmedGroupRegistrationsAsync(dbContext, cancellationToken);
        }


        //Set Session status to be completed after the session past the scheduled time for group course
        public async Task UpdateCompletedSessionsAsync(int courseId)
        {
            await _enrollmentRepository.UpdateCompletedSessionsAsync(courseId);
        }

        //Set Session status to be completed after the session past the scheduled time for group course
        public async Task UpdateCompletedSessionsAsync(AppDbContext dbContext, int courseId, CancellationToken cancellationToken)
        {
            await _enrollmentRepository.UpdateCompletedSessionsAsync(dbContext, courseId, cancellationToken);
        }


        //Set Session status of children registration to be canceled 
        public async Task UpdateChildCanceledSessionsAsync(int enrollmentId, string staffNote)
        {
            await _enrollmentRepository.UpdateChildCanceledSessionsAsync(enrollmentId, staffNote);
        }

        public async Task<bool> CancelSessionAndChildRegistrationsAsync(CourseEnrollment session, string? staffNote)
        {
            return await _enrollmentRepository.CancelSessionAndChildRegistrationsAsync(session, staffNote);
        }


        //This is set Status to "Deleted", not actually delete the record. All the Delete change made by Coach can be seen by Coach and Parent.
        public async Task<bool> RemoveScheduleAsync(int enrollmentId, string coachNote)
        {
            //Enrollment removal is only allowed for courses that have not started.
            var enrollment = await _enrollmentRepository.GetAsync(enrollmentId);
            if (enrollment == null)
                throw new ArgumentException("Invalid scheduled course.");

            if (enrollment.Status == "Scheduled" || enrollment.Status == "RequestToReschedule")
            {
                //throw new ArgumentException("This is not scheduled");
                enrollment.Status = "Deleted";
                enrollment.CoachNote = coachNote;
            }

            //if (coachNote == "MISTAKE")
            if (string.Equals(coachNote?.Trim(), "MISTAKE", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    //return await _enrollmentRepository.RemoveAsync(enrollmentId);
                    return await _enrollmentRepository.DeleteAsync(enrollment);
                }

                catch (Exception ex)
                {
                    throw new Exception(ex.Message, ex.InnerException);
                }

            }

            else 
            { 
                try
                {
                    //return await _enrollmentRepository.RemoveAsync(enrollmentId);
                    return await _enrollmentRepository.UpdateAsync(enrollment);
                }

                catch (Exception ex)
                {
                    throw new Exception(ex.Message, ex.InnerException);
                }
            }
        }

        //Get Scheduled Sessions (Include Group Course Session and Private Course Sessions)
        public async Task<IEnumerable<CourseEnrollment>> GetScheduledSessionsByChildAsync(int childId)
        {
          
            Child? child = await _childRepository.GetAsync(childId);
            if (child == null)
                throw new ArgumentException("Invalid child.");

            return await _enrollmentRepository.GetEnrollmentsByChildAsync(childId, "Scheduled");
        }


        //Get Registered Sessions (For Group Course Sessions), these sessions need to be confirmed by parent to change status to 'Scheduled'
        public async Task<IEnumerable<CourseEnrollment>> GetScheduledSessionsToConfirmByChildAsync(int childId)
        {

            Child? child = await _childRepository.GetAsync(childId);
            if (child == null)
                throw new ArgumentException("Invalid child.");

            return await _enrollmentRepository.GetScheduledSessionsToConfirmByChildAsync(childId);
        }

        public async Task<IEnumerable<PrivateCourseEnrollmentViewModel>> GetPrivateEnrollmentsViewByChildAsync(int childId, String status)
        {
            return await _enrollmentRepository.GetPrivateEnrollmentsViewByChildAsync(childId, status);
        }


        public async Task<IEnumerable<CourseEnrollment>> GetRegisteredByCourseChildAsync(int courseId, int childId)
        {
            Child? child = await _childRepository.GetAsync(childId);
            if (child == null)
                throw new ArgumentException("Invalid child.");
            return await _enrollmentRepository.GetEnrollmentsByCourseChildAsync(courseId, childId, "Registered");
        }


        public async Task<IEnumerable<CourseEnrollment>> GetSchedulesByCourseChildAsync(int courseId, int childId)
        {
            Child? child = await _childRepository.GetAsync(childId);
            if (child == null)
                throw new ArgumentException("Invalid child.");
            return await _enrollmentRepository.GetEnrollmentsByCourseChildAsync(courseId, childId, "Scheduled");
        }


        public async Task<IEnumerable<CourseEnrollment>> GetWaitToCompleteByCourseChildAsync(int courseId, int childId)
        {
            Child? child = await _childRepository.GetAsync(childId);
            if (child == null)
                throw new ArgumentException("Invalid child.");
            //return await _enrollmentRepository.GetEnrollmentsByCourseChildAsync(courseId, childId, "Scheduled");
            return await _enrollmentRepository.GetOverduedEnrollmentsByCourseChildAsync(courseId, childId, "Scheduled");
        }

        public async Task<IEnumerable<CourseEnrollment>> GetCompletesByCourseChildAsync(int courseId, int childId)
        {
            Child? child = await _childRepository.GetAsync(childId);
            if (child == null)
                throw new ArgumentException("Invalid child.");
            return await _enrollmentRepository.GetEnrollmentsByCourseChildAsync(courseId, childId, "Completed");
        }

        public async Task<IEnumerable<CourseEnrollment>> GetDeletedByCourseChildAsync(int courseId, int childId)
        {
            Child? child = await _childRepository.GetAsync(childId);
            if (child == null)
                throw new ArgumentException("Invalid child.");
            return await _enrollmentRepository.GetEnrollmentsByCourseChildAsync(courseId, childId, "Deleted");
        }


        public async Task<IEnumerable<CourseEnrollment>> GetEnrollmentsByCourseChildAsync(int courseId, int childId)
        {
            Child? child = await _childRepository.GetAsync(childId);
            if (child == null)
                throw new ArgumentException("Invalid child.");
            return await _enrollmentRepository.GetEnrollmentsByCourseChildAsync(courseId, childId);

        }


        public async Task<IEnumerable<CourseEnrollment>> GetEnrollments2ByCourseChildAsync(int courseId, int childId)
        {
            Child? child = await _childRepository.GetAsync(childId);
            if (child == null)
                throw new ArgumentException("Invalid child.");
            return await _enrollmentRepository.GetEnrollments2ByCourseChildAsync(courseId, childId);

        }


        public async Task<int?> GetEnrollmentIdByChildAndCourseAsync(int courseId, int childId, string status)
        {
            
            return await _enrollmentRepository.GetEnrollmentIdByChildAndCourseAsync(courseId, childId, status);

        }


        public async Task<IEnumerable<CourseEnrollment>> GetUpcomingEnrollmentsByCourseChildAsync(int courseId, int childId)
        {
            Child? child = await _childRepository.GetAsync(childId);
            if (child == null)
                throw new ArgumentException("Invalid child.");
            return await _enrollmentRepository.GetUpcomingEnrollmentsByCourseChildAsync(courseId, childId);

        }

        public async Task<IEnumerable<CourseEnrollment>> GetSchedulesByRootEnrollmentAsync(int rootEnrollmentId) =>
            await _enrollmentRepository.GetSessionsByRootEnrollmentAsync(rootEnrollmentId, "Scheduled");

        public async Task<IEnumerable<CourseEnrollment>> GetWaitToCompleteByRootEnrollmentAsync(int rootEnrollmentId) =>
            await _enrollmentRepository.GetOverdueSessionsByRootEnrollmentAsync(rootEnrollmentId, "Scheduled");

        public async Task<IEnumerable<CourseEnrollment>> GetCompletesByRootEnrollmentAsync(int rootEnrollmentId) =>
            await _enrollmentRepository.GetSessionsByRootEnrollmentAsync(rootEnrollmentId, "Completed");

        public async Task<IEnumerable<CourseEnrollment>> GetDeletedByRootEnrollmentAsync(int rootEnrollmentId) =>
            await _enrollmentRepository.GetSessionsByRootEnrollmentAsync(rootEnrollmentId, "Deleted");

        public async Task<IEnumerable<CourseEnrollment>?> GetPrivateProgressSessionsAsync(int rootEnrollmentId, int childId, int courseId)
        {
            var registration = await _enrollmentRepository.GetAsync(rootEnrollmentId);
            if (registration == null
                || registration.ChildID != childId
                || registration.CourseID != courseId
                || registration.EnrollmentID_Ref != null
                || registration.Status != "Confirmed"
                || registration.Course?.CourseType != "Private")
            {
                return null;
            }

            return await _enrollmentRepository.GetPrivateProgressSessionsAsync(rootEnrollmentId, childId, courseId);
        }

        public async Task<IEnumerable<CourseEnrollment>> GetUpcomingByRootEnrollmentAsync(int rootEnrollmentId) =>
            await _enrollmentRepository.GetUpcomingSessionsByRootEnrollmentAsync(rootEnrollmentId);

        public async Task<int> GetCountedSessionCountByRootEnrollmentAsync(int rootEnrollmentId) =>
            await _enrollmentRepository.GetCountedSessionCountByRootEnrollmentAsync(rootEnrollmentId);


        public async Task<bool> CompleteSessionAsync(int enrollmentId, decimal actualHours, string coachNote)
        {
            //Enrollment removal is only allowed for courses that have not started.
            var enrollment = await _enrollmentRepository.GetAsync(enrollmentId);
            if (enrollment == null)
                throw new ArgumentException("Invalid scheduled session.");

            if (enrollment.Status != "Scheduled")
                //throw new ArgumentException("This is not scheduled");
                return false;

            if (actualHours < 0)
            {
                throw new Exception("Actual Hours must be equal or greater than zero.");
            }

            enrollment.Status = "Completed";
            enrollment.ActualHours = actualHours;
            enrollment.CoachNote = coachNote;

            if(enrollment.ScheduledAt.HasValue && enrollment.ScheduledHours.HasValue && DateTime.UtcNow < enrollment.ScheduledAt.Value.AddHours((double)enrollment.ScheduledHours))
            {
                throw new Exception("You’ll be able to complete the session only after the scheduled date has passed.");
            }
            enrollment.UpdatedDate = DateTime.UtcNow;

            try
            {
                return await _enrollmentRepository.UpdateAsync(enrollment);
            }

            catch (Exception ex)
            {
                throw new Exception(ex.Message, ex.InnerException);
            }
        }

        public async Task<bool> UpdateCoachNoteAsync(int enrollmentId, string? coachNote)
        {
            var enrollment = await _enrollmentRepository.GetAsync(enrollmentId);
            if (enrollment == null)
                throw new KeyNotFoundException("Session not found.");

            enrollment.CoachNote = coachNote?.Trim();
            enrollment.UpdatedDate = DateTime.UtcNow;

            return await _enrollmentRepository.UpdateAsync(enrollment);
        }


        //Update course to be completed for private and group course
        public async Task<bool> UpdateCompletedCoursesAsync()
        {
            return await _enrollmentRepository.UpdateCompletedCoursesAsync();
        }


        //Update course to be completed for private and group course
        public async Task<bool> UpdateCompletedCoursesAsync(AppDbContext dbContext, CancellationToken cancellationToken)
        {
            return await _enrollmentRepository.UpdateCompletedCoursesAsync(dbContext, cancellationToken);
        }



        public async Task<List<int?>> GetChildrenWithRequestsOrConcernsAsync()
        {
            return await _enrollmentRepository.GetChildrenWithRequestsOrConcernsAsync();
        }

        public async Task<List<int?>> GetChildrenWithConcernsAsync()
        {
            return await _enrollmentRepository.GetChildrenWithScheduleConcernsAsync();
        }

        public async Task<List<int>> GeEnrollmentsWithScheduleConcernsAsync()
        {
            return await _enrollmentRepository.GetEnrollmentsWithScheduleConcernsAsync();
        }


        //public async Task<bool> UpdateCourseStatusToConfirmedAsync(int courseId)
        //{

        //    return await _enrollmentRepository.UpdateCourseStatusToScheduledAsync(courseId);

        //}


        public async Task<bool> UpdateCourseEnrollmentStatusToConfirmedAsync(int enrollmentId)
        {

            return await _enrollmentRepository.UpdateCourseEnrollmentStatusToConfirmedAsync(enrollmentId);

        }

        public Task<PaidCourseConfirmationResult> ConfirmPaidCourseRegistrationAsync(
            int enrollmentId,
            int childId) =>
            _enrollmentRepository.ConfirmPaidCourseRegistrationAsync(enrollmentId, childId);


        public async Task<IEnumerable<CalendarSchedule>> GetCoachSchedulesAsync(int coachId)
        {
            return await _enrollmentRepository.GetCoachSchedulesAsync(coachId);
        }


        public async Task<bool> UpdateCoachSchedule(UpdateCoachScheduleViewModel vm)
        {
            return await _enrollmentRepository.UpdateCoachSchedule(vm);
        }

        //public async Task<IEnumerable<Child>> GetChildrenByCourseAsync(int courseId)
        //{
        //    return await _enrollmentRepository.GetChildrenByCourseAsync(courseId);
        //}

        //public async Task<IEnumerable<CourseEnrollmentData>> GetSessionsByCourseAsyn(int courseId)
        //{
        //    return await _enrollmentRepository.GetSessionsByCourseAsyn(courseId);
        //}

        public async Task<SessionAttendanceViewModel> GetAttendanceAsync(int courseId)
        {
            var course = await _courseRepository.GetAsync(courseId);
            var children = await _enrollmentRepository.GetChildrenByCourseAsync(courseId);
            var sessionsData = await _enrollmentRepository.GetSessionsDataByCourseAsyn(courseId);

            var vm = new SessionAttendanceViewModel();

            vm.Course = course;

            foreach (var c in children)
            {
                vm.ChildrenList.Add(new ChildInfo
                {
                    ChildID = c.ChildID,
                    Name = c.Name
                });
            }

            var sessionsGroup = sessionsData.GroupBy(s => s.ScheduledAt);

            foreach (var session in sessionsGroup)
            {
                var sessionInfo = new SessionInfo
                {
                    ScheduledAt = session.Key,
                    CoachNote = session.Select(s => s.CoachNote).FirstOrDefault(note => !string.IsNullOrWhiteSpace(note))
                };

                foreach (var s in session)
                {
                    if (s.ChildID.HasValue)
                        sessionInfo.Children[s.ChildID.Value] = s.Status;
                }

                vm.Sessions.Add(sessionInfo);
            }

            return vm;
        }

        public async Task<bool> UpdateCoachNoteForAttendanceSessionAsync(int courseId, DateTime scheduledAt, string? coachNote) =>
            await _enrollmentRepository.UpdateCoachNoteForAttendanceSessionAsync(courseId, scheduledAt, coachNote);

        public List<StudentCourseCountDto> GetTopStudents()
        {
            // You can add business logic here later
            return _enrollmentRepository.GetTopStudents();
        }

        public List<CourseDto> GetCoursesByStudent(int childId)
        {
            return _enrollmentRepository.GetCoursesByStudent(childId);
        }

    }


}





