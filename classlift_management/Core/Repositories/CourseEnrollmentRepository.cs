using Core.Contexts;
using Core.DTOs;
using Core.DTOs.Report;
using Core.Interfaces;
using Core.Models;
using Core.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;




namespace Core.Repositories
{
    public class CourseEnrollmentRepository : ICourseEnrollmentRepository
    {
        private readonly AppDbContext _context;
        private readonly CurrentTenant? _currentTenant;

        public CourseEnrollmentRepository(AppDbContext context, CurrentTenant? currentTenant = null)
        {
            _context = context;
            _currentTenant = currentTenant;
        }

        public async Task<bool> AddAsync(CourseEnrollment enrollment)
        {
            //_context.Attach(enrollment.Child);
            await _context.CourseEnrollments.AddAsync(enrollment);
            return await _context.SaveChangesAsync() > 0;
        }

        public async Task<IReadOnlyList<int>> AddPrivateSessionSeriesAsync(
            IReadOnlyList<CourseEnrollment> sessions)
        {
            if (sessions.Count == 0)
                return Array.Empty<int>();

            await using var transaction = await _context.Database.BeginTransactionAsync();
            await EnsureCoachHasNoScheduleConflictAsync(sessions[0].CourseID, sessions);

            await _context.CourseEnrollments.AddRangeAsync(sessions);
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
            return sessions.Select(session => session.EnrollmentID).ToList();
        }

        public async Task<IReadOnlyList<int>> AddGroupSessionSeriesAsync(
            IReadOnlyList<CourseEnrollment> sessions,
            User user)
        {
            if (sessions.Count == 0)
                return Array.Empty<int>();

            await using var transaction = await _context.Database.BeginTransactionAsync();
            var courseId = sessions[0].CourseID;
            await EnsureCoachHasNoScheduleConflictAsync(courseId, sessions);

            var registrations = (await _context.CourseEnrollments
                    .Include(enrollment => enrollment.Child)
                    .Where(enrollment => enrollment.CourseID == courseId
                        && enrollment.EnrollmentID_Ref == null
                        && enrollment.ChildID.HasValue
                        && (enrollment.Status == "Registered" || enrollment.Status == "Confirmed"))
                    .ToListAsync())
                .GroupBy(enrollment => enrollment.ChildID!.Value)
                .Select(group => group
                    .OrderByDescending(enrollment => enrollment.Status == "Confirmed")
                    .First())
                .ToList();

            foreach (var session in sessions)
            {
                await _context.CourseEnrollments.AddAsync(session);
                await _context.SaveChangesAsync();

                var childSessions = registrations.Select(registration => new CourseEnrollment
                {
                    ChildID = registration.ChildID,
                    CourseID = courseId,
                    EnrollmentID_Ref = session.EnrollmentID,
                    ScheduledAt = session.ScheduledAt,
                    ScheduledLocalTime = session.ScheduledLocalTime,
                    ScheduledTimeZoneId = session.ScheduledTimeZoneId,
                    ScheduledHours = session.ScheduledHours,
                    Location = session.Location,
                    StaffNote = session.StaffNote,
                    CreatedBy = user.Id,
                    CreatedDate = DateTime.UtcNow,
                    Status = registration.Status == "Confirmed" ? "Scheduled" : "Registered"
                });
                await _context.CourseEnrollments.AddRangeAsync(childSessions);
            }

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
            return sessions.Select(session => session.EnrollmentID).ToList();
        }

        private async Task EnsureCoachHasNoScheduleConflictAsync(
            int courseId,
            IReadOnlyList<CourseEnrollment> proposedSessions)
        {
            var course = await _context.Courses
                .AsNoTracking()
                .FirstOrDefaultAsync(item => item.CourseID == courseId);
            if (course == null)
                throw new ArgumentException("Course not found.");

            var proposedRanges = proposedSessions.Select(session => new
            {
                Start = session.ScheduledAt!.Value,
                End = session.ScheduledAt.Value.AddHours((double)session.ScheduledHours!.Value)
            }).OrderBy(range => range.Start).ToList();

            for (var index = 1; index < proposedRanges.Count; index++)
            {
                if (proposedRanges[index].Start < proposedRanges[index - 1].End)
                    throw new InvalidOperationException(
                        "The requested session series contains overlapping times. No sessions were added.");
            }

            var earliestStart = proposedRanges[0].Start;
            var latestEnd = proposedRanges.Max(range => range.End);
            var existingSessions = await _context.CourseEnrollments
                .AsNoTracking()
                .Where(session => session.Course.CoachID == course.CoachID
                    && session.ScheduledAt.HasValue
                    && session.ScheduledHours.HasValue
                    && session.Status != "Canceled"
                    && session.Status != "Deleted"
                    && session.ScheduledAt.Value < latestEnd)
                .Select(session => new { session.ScheduledAt, session.ScheduledHours })
                .ToListAsync();

            var hasConflict = existingSessions.Any(existing =>
            {
                var existingStart = existing.ScheduledAt!.Value;
                var existingEnd = existingStart.AddHours((double)existing.ScheduledHours!.Value);
                return existingEnd > earliestStart
                    && proposedRanges.Any(proposed =>
                        existingStart < proposed.End && existingEnd > proposed.Start);
            });

            if (hasConflict)
            {
                var providerName = _currentTenant?.Terminology.ProviderSingular;
                if (string.IsNullOrWhiteSpace(providerName))
                    providerName = "Coach";

                throw new InvalidOperationException(
                    $"The {providerName} already has another course scheduled during one or more selected times. No sessions were added.");
            }
        }

        public async Task<bool> RemoveAsync(int enrollmentId)
        {
            var enrollment = await _context.CourseEnrollments.FindAsync(enrollmentId);
            if (enrollment == null) return false;

            _context.CourseEnrollments.Remove(enrollment);
            return await _context.SaveChangesAsync() > 0;
        }

      

        public async Task<CourseEnrollment> GetAsync(int enrollmentId)
        {
            return await _context.CourseEnrollments
                .Include(e => e.Child)
                .Include(e => e.Course)
                .FirstOrDefaultAsync(e => e.EnrollmentID == enrollmentId);
        }

        public async Task<bool> UpdateAsync(CourseEnrollment entity)
        {
            try
            {
                _context.CourseEnrollments.Update(entity);
                await _context.SaveChangesAsync();  // Commit the changes asynchronously
                return true;
            }
            catch (Exception)
            {
                return false; // Return failure in case of an exception
            }
        }

        public async Task<bool> UpdateSchedulePreferenceAsync(
            int childId,
            int courseId,
            string? preference,
            DateTime updatedAt,
            CancellationToken cancellationToken = default)
        {
            var root = await _context.CourseEnrollments
                .Include(enrollment => enrollment.Course)
                .SingleOrDefaultAsync(enrollment =>
                    enrollment.EnrollmentID_Ref == null
                    && enrollment.ChildID == childId
                    && enrollment.CourseID == courseId
                    && enrollment.Status == "Confirmed"
                    && enrollment.Course.CourseType == "Private"
                    && enrollment.Course.PrivateSchedulingMode == "Coach",
                    cancellationToken);

            if (root == null)
                return false;

            if (root.Course.SessionCount.HasValue)
            {
                var countedSessions = await _context.CourseEnrollments
                    .CountAsync(session =>
                        session.EnrollmentID_Ref == root.EnrollmentID
                        && session.Status != "Deleted"
                        && session.Status != "Canceled",
                        cancellationToken);

                if (root.Course.SessionCount.Value - countedSessions <= 0)
                    return false;
            }

            root.SchedulePreference = preference;
            root.SchedulePreferenceUpdatedAt = updatedAt;
            return await _context.SaveChangesAsync(cancellationToken) > 0;
        }

        public async Task<bool> UpdateSessionAndChildStaffNotesAsync(CourseEnrollment session)
        {
            var existingSession = await _context.CourseEnrollments
                .FirstOrDefaultAsync(e => e.EnrollmentID == session.EnrollmentID);
            if (existingSession == null)
                return false;

            existingSession.Status = session.Status;
            existingSession.StaffNote = session.StaffNote;
            existingSession.ParentNote = session.ParentNote;
            existingSession.Location = session.Location;

            var childSessions = await _context.CourseEnrollments
                .Where(e => e.EnrollmentID_Ref == session.EnrollmentID)
                .ToListAsync();

            foreach (var childSession in childSessions)
            {
                childSession.StaffNote = session.StaffNote;
                childSession.Location = session.Location;
            }

            await _context.SaveChangesAsync();
            return true;
        }


        public async Task<bool> DeleteAsync(CourseEnrollment entity)
        {
            try
            {
                _context.CourseEnrollments.Remove(entity);
                await _context.SaveChangesAsync();  // Commit the changes asynchronously
                return true;
            }
            catch (Exception)
            {
                return false; // Return failure in case of an exception
            }
        }

        //Get Registered/Scheduled/completed/request to schedule/request to leave/deleted group or private course session
        public async Task<IEnumerable<CourseEnrollment>> GetEnrollmentsByChildAsync(int childId, string status)
        {
            return await _context.CourseEnrollments
                .Include(e => e.Course)
                .Include(e => e.Course.Coach)
                .Include(e => e.Course.Specialty)
                .Where(e => e.ChildID != null &&e.ChildID == childId && e.Status == status && e.EnrollmentID_Ref != null)
                .OrderBy(e => e.CourseID)
                .OrderBy(e => e.ScheduledAt)
                .ToListAsync();
        }


        public async Task<IEnumerable<CourseEnrollment>> GetFinishedEnrollmentsByChildAsync(int childId)
        {
            var torontoNow = DateTime.UtcNow;

            return await _context.CourseEnrollments
                .Include(e => e.Course)
                .Include(e => e.Course.Coach)
                .Include(e => e.Course.Specialty)
                .Where(e => e.ChildID != null && e.ChildID == childId && e.Status == "Completed" && e.EnrollmentID_Ref != null && ((DateTime)e.ScheduledAt).AddHours((double)e.ScheduledHours) <= torontoNow)
                .OrderBy(e => e.CourseID)
                .OrderBy(e => e.ScheduledAt)
                .ToListAsync();
        }

        public async Task<IEnumerable<CourseEnrollment>> GetPrivateProgressSessionsAsync(int rootEnrollmentId, int childId, int courseId)
        {
            return await _context.CourseEnrollments
                .Where(e => e.EnrollmentID_Ref == rootEnrollmentId
                    && e.ChildID == childId
                    && e.CourseID == courseId
                    && (e.Status == "Scheduled"
                        || e.Status == "Completed"
                        || e.Status == "Deleted"
                        || e.Status == "RequestToReschedule")
                    && e.ScheduledAt.HasValue)
                .OrderBy(e => e.ScheduledAt)
                .ToListAsync();
        }

        //Get Registered/Completed records of root course registration
        public async Task<IEnumerable<CourseEnrollment>> GetRootEnrollmentsByChildAsync(int childId, string status)
        {
            return await _context.CourseEnrollments
                .Include(e => e.Course)
                .Include(e => e.Course.Coach)
                .Include(e => e.Course.Specialty)
                .Where(e => e.ChildID != null && e.ChildID == childId && e.EnrollmentID_Ref == null && e.Status == status)
                .OrderBy(e => e.CourseID)
                .OrderBy(e => e.ScheduledAt)
                .ToListAsync();
        }
        //Return Group Course Schedule/Deleted sessions, this is the status of the group sessions before confirming
        public async Task<IEnumerable<CourseEnrollment>> GetScheduledSessionsToConfirmByChildAsync(int childId)
        {
            return await _context.CourseEnrollments
                .Include(e => e.Course)
                .Include(e => e.Course.Coach)
                .Include(e => e.Course.Specialty)
                .Where(e => e.ChildID != null && e.ChildID == childId && (e.Status == "Registered") && e.Course.CourseType=="Group" && e.EnrollmentID_Ref != null)
                .OrderBy(e => e.CourseID)
                .OrderBy(e => e.ScheduledAt)
                .ToListAsync();
        }


        public async Task<IEnumerable<CourseEnrollment>> GetEnrollmentsByChildAsync(int childId)
        {
            return await _context.CourseEnrollments
                .Include(e => e.Course)
                .Include(e => e.Course.Coach)
                .Include(e => e.Course.Specialty)
                .Where(e => e.ChildID != null && e.ChildID == childId &&  e.EnrollmentID_Ref != null)
                .OrderBy(e => e.CourseID)
                .OrderBy(e => e.ScheduledAt)
                .ToListAsync();
        }

        //Coach-managed Private: include Scheduled/RequestToReschedule/Deleted.
        //Staff-managed Private: keep current and legacy request statuses visible, but read-only to the participant.
        //Group: include Scheduled/RequestToLeave/OnLeave/Canceled.
        public async Task<IEnumerable<CourseEnrollment>> GetUpcomingEnrollmentsByChildAsync(int childId)
        {
            var torontoNow = DateTime.UtcNow;
            return await _context.CourseEnrollments
                .Include(e => e.Course)
                .Include(e => e.Course.Coach)
                .Include(e => e.Course.Specialty)
                .Where(e => e.ChildID != null && e.ChildID == childId && e.EnrollmentID_Ref != null
                    && (e.Course.CourseType == "Private"
                        ? e.Course.PrivateSchedulingMode == "Staff"
                            ? e.Status == "Scheduled" ||  e.Status == "Deleted"
                            : e.Status == "Scheduled" || e.Status == "RequestToReschedule" || e.Status == "Deleted"
                        : e.Status == "Scheduled" || e.Status == "RequestToLeave" || e.Status == "OnLeave" || e.Status == "Canceled")
                    && ((DateTime)e.ScheduledAt).AddHours((double)e.ScheduledHours) >= torontoNow)
                .OrderBy(e => e.CourseID)
                .OrderBy(e => e.ScheduledAt)
                .ToListAsync();
        }


        //Get registered and completed course information, so that these course won't be registered again
        //Get Registered courses for a child, include number of scheduled sessions, number of completed sessions, number of canceled sessions, number of on leave sessions, number of request to reschedule sessions, number of request to leave sessions
        public async Task<IEnumerable<CourseEnrollmentViewModel>> GetRegisteredEnrollmentsByChildAsync(int childId)  
        {
            return await _context.CourseEnrollments
           .Include(e => e.Course)
           .Include(e => e.Course.Coach)
           .Include(e => e.Course.Specialty)
           
           
           .Where(e => e.ChildID == childId && ((e.Status == "Registered" || e.Status == "Confirmed" || e.Status == "Scheduled" || e.Status == "Completed" ) && e.EnrollmentID_Ref == null))  //Not included those registered to session
           .OrderBy(e => e.CreatedDate)
           .Select(e => new CourseEnrollmentViewModel
           {
               
               CourseID = e.CourseID,
               CourseType = e.Course.CourseType,
               PrivateSchedulingMode = e.Course.PrivateSchedulingMode,
               IsActive = e.Course.IsActive,
               CourseStatus = e.Course.CourseStatus,
               SessionCount = e.Course.SessionCount,
               ChildID = e.ChildID,
               EnrollmentID = e.EnrollmentID,
               
               Title = e.Course.Title,
               CoachName = e.Course.Coach != null ? e.Course.Coach.Name : "N/A",
               SpecialtyName = e.Course.Specialty.Title,
               HourlyCost = e.Course.HourlyCost,
               SessionCost = e.Course.SessionCost,
               Status = e.Status,
               RegisteredSessions = _context.CourseEnrollments.Count(c => c.Status == "Registered" && (e.Course.CourseType == "Private" ? c.EnrollmentID_Ref == e.EnrollmentID : c.ChildID == e.ChildID && c.CourseID == e.CourseID && c.EnrollmentID_Ref != null)),
               ScheduledSessions = _context.CourseEnrollments.Count(c => c.Status == "Scheduled" && (e.Course.CourseType == "Private" ? c.EnrollmentID_Ref == e.EnrollmentID : c.ChildID == e.ChildID && c.CourseID == e.CourseID && c.EnrollmentID_Ref != null)),
               CompletedSessions = _context.CourseEnrollments.Count(c => c.Status == "Completed" && (e.Course.CourseType == "Private" ? c.EnrollmentID_Ref == e.EnrollmentID : c.ChildID == e.ChildID && c.CourseID == e.CourseID && c.EnrollmentID_Ref != null)),
               CanceledSessions = _context.CourseEnrollments.Count(c => c.Status == "Canceled" && (e.Course.CourseType == "Private" ? c.EnrollmentID_Ref == e.EnrollmentID : c.ChildID == e.ChildID && c.CourseID == e.CourseID && c.EnrollmentID_Ref != null)),
               OnLeaveSessions = _context.CourseEnrollments.Count(c => c.Status == "OnLeave" && (e.Course.CourseType == "Private" ? c.EnrollmentID_Ref == e.EnrollmentID : c.ChildID == e.ChildID && c.CourseID == e.CourseID && c.EnrollmentID_Ref != null)),
               RequestToLeaveSessions = _context.CourseEnrollments.Count(c => c.Status == "RequestToLeave" && (e.Course.CourseType == "Private" ? c.EnrollmentID_Ref == e.EnrollmentID : c.ChildID == e.ChildID && c.CourseID == e.CourseID && c.EnrollmentID_Ref != null)),
               RequestToRescheduleSessions = _context.CourseEnrollments.Count(c => c.Status == "RequestToReschedule" && (e.Course.CourseType == "Private" ? c.EnrollmentID_Ref == e.EnrollmentID : c.ChildID == e.ChildID && c.CourseID == e.CourseID && c.EnrollmentID_Ref != null)),
                                                                                                                                                                                                           // NEW: get IsPaid from Fees
               IsPaid = _context.Fees
                        .Where(f => f.CourseEnrollmentID == e.EnrollmentID)
                        .Select(f => f.IsPaid)
                        .FirstOrDefault(),
               TotalCost = _context.Fees
                        .Where(f => f.CourseEnrollmentID == e.EnrollmentID)
                        .Select(f => f.TotalCost)
                        .FirstOrDefault(),
               PaymentModel = _context.Fees
                        .Where(f => f.CourseEnrollmentID == e.EnrollmentID)
                        .Select(f => f.PaymentModel)
                        .FirstOrDefault(),
               PaymentDescription = _context.Fees
                        .Where(f => f.CourseEnrollmentID == e.EnrollmentID)
                        .Select(f => f.Description)
                        .FirstOrDefault()
           })
           .OrderBy(e => e.CourseID)
           .ToListAsync();
        }

        //Return all children's enrollments with a course
        public async Task<IEnumerable<CourseEnrollment>> GetEnrollmentsByCourseAsync(int courseId)
        {
            return await _context.CourseEnrollments
                .Include(e => e.Child)
                .Where(e => e.CourseID == courseId && e.EnrollmentID_Ref != null)
                .ToListAsync();
        }

        public async Task<IEnumerable<CourseEnrollment>> GetEnrollmentsByCourseChildAsync(int courseId, int childId, string status)
        {
            return await _context.CourseEnrollments
                .Include(e => e.Child)
                .Include(e => e.Course)
                .Where(e => e.CourseID == courseId && e.ChildID == childId && e.Status == status && e.EnrollmentID_Ref !=null)
                .OrderBy (e => e.ScheduledAt)
                .ToListAsync();
        }


        public async Task<int?> GetEnrollmentIdByChildAndCourseAsync(int courseId, int childId, string status)
        {
            return await _context.CourseEnrollments
               
                .Where(e => e.CourseID == courseId && e.ChildID == childId && e.Status == status && e.EnrollmentID_Ref == null)
                .Select(e => (int?)e.EnrollmentID)
                .FirstOrDefaultAsync();
        }


        public async Task<IEnumerable<CourseEnrollment>> GetOverduedEnrollmentsByCourseChildAsync(int courseId, int childId, string status)
        {
            var torontoNow = DateTime.UtcNow;

            return await _context.CourseEnrollments
                .Include(e => e.Child)
                .Include(e => e.Course)
                .Where(e => e.CourseID == courseId && 
                            e.ChildID == childId && 
                            e.Status == status && 
                            e.EnrollmentID_Ref != null 
                            && ((DateTime)e.ScheduledAt).AddHours((double)e.ScheduledHours) < torontoNow
                      )
                .OrderBy(e => e.ScheduledAt)
                .ToListAsync();
        }

        //Include Registered/Scheduled/Canceled/Completed/RequestToReschedule/RequestToCancel (not include Deleted)
        public async Task<IEnumerable<CourseEnrollment>> GetEnrollmentsByCourseChildAsync(int courseId, int childId)
        {
            return await _context.CourseEnrollments
                .Include(e => e.Child)
                .Include(e => e.Course)
                .Where(e => e.CourseID == courseId && e.ChildID == childId && e.EnrollmentID_Ref != null && e.Status != "Deleted")
                .OrderBy(e => e.ScheduledAt)
                .ToListAsync();
        }

        //Include Registered/Scheduled/Completed/RequestToReschedule/RequestToCancel (not include Deleted, Canceled)
        public async Task<IEnumerable<CourseEnrollment>> GetEnrollments2ByCourseChildAsync(int courseId, int childId)
        {
            return await _context.CourseEnrollments
                .Include(e => e.Child)
                .Include(e => e.Course)
                .Where(e => e.CourseID == courseId && e.ChildID == childId && e.EnrollmentID_Ref != null && e.Status != "Deleted" && e.Status != "Canceled")
                .OrderBy(e => e.ScheduledAt)
                .ToListAsync();
        }



        //Include /Scheduled/RequestToReschedule/RequestToCancel/Canceled/Deleted (not include Registered, Completed )
        public async Task<IEnumerable<CourseEnrollment>> GetUpcomingEnrollmentsByCourseChildAsync(int courseId, int childId)
        {
            var torontoNow = DateTime.UtcNow;
            return await _context.CourseEnrollments
                .Include(e => e.Child)
                .Include(e => e.Course)
                .Where(e => e.CourseID == courseId && e.ChildID == childId && e.EnrollmentID_Ref != null && e.Status != "Registered" && e.Status != "Completed" && ((DateTime)e.ScheduledAt).AddHours((double)e.ScheduledHours)>=torontoNow)
                .OrderBy(e => e.ScheduledAt)
                .ToListAsync();
        }

        public async Task<IEnumerable<CourseEnrollment>> GetSessionsByRootEnrollmentAsync(
            int rootEnrollmentId,
            string status)
        {
            return await _context.CourseEnrollments
                .Include(e => e.Child)
                .Include(e => e.Course)
                .Where(e => e.EnrollmentID_Ref == rootEnrollmentId && e.Status == status)
                .OrderBy(e => e.ScheduledAt)
                .ToListAsync();
        }

        public async Task<IEnumerable<CourseEnrollment>> GetOverdueSessionsByRootEnrollmentAsync(
            int rootEnrollmentId,
            string status)
        {
            var now = DateTime.UtcNow;
            return await _context.CourseEnrollments
                .Include(e => e.Child)
                .Include(e => e.Course)
                .Where(e => e.EnrollmentID_Ref == rootEnrollmentId
                    && e.Status == status
                    && e.ScheduledAt.HasValue
                    && e.ScheduledHours.HasValue
                    && e.ScheduledAt.Value.AddHours((double)e.ScheduledHours.Value) < now)
                .OrderBy(e => e.ScheduledAt)
                .ToListAsync();
        }

        public async Task<IEnumerable<CourseEnrollment>> GetUpcomingSessionsByRootEnrollmentAsync(
            int rootEnrollmentId)
        {
            var now = DateTime.UtcNow;
            return await _context.CourseEnrollments
                .Include(e => e.Child)
                .Include(e => e.Course)
                .Where(e => e.EnrollmentID_Ref == rootEnrollmentId
                    && e.Status != "Registered"
                    && e.Status != "Completed"
                    && e.ScheduledAt.HasValue
                    && e.ScheduledHours.HasValue
                    && e.ScheduledAt.Value.AddHours((double)e.ScheduledHours.Value) >= now)
                .OrderBy(e => e.ScheduledAt)
                .ToListAsync();
        }

        public async Task<int> GetCountedSessionCountByRootEnrollmentAsync(int rootEnrollmentId)
        {
            return await _context.CourseEnrollments.CountAsync(e =>
                e.EnrollmentID_Ref == rootEnrollmentId
                && e.Status != "Deleted"
                && e.Status != "Canceled");
        }





        //public async Task<IEnumerable<CourseEnrollment>> GetEnrollmentsByCoachAsync(int coachId, string status)
        //{
        //    return await _context.CourseEnrollments
        //        .Include(e => e.Child)
        //        .Include(e => e.Child.City)
        //        .Include(e => e.Course.Coach)
        //        .Where(e => e.Course.Coach.CoachID == coachId && e.Status == status)
        //        .OrderByDescending(e => e.CreatedDate)
        //        .ToListAsync();
        //}


        //return the children who registered/canceled/completed courses
        public async Task<IEnumerable<CourseEnrollment>> GetEnrollmentsByCourseAsync(int courseId, string status)
        {
            return await _context.CourseEnrollments
                .Include(e => e.Child)
                .ThenInclude(c => c.City)
                .Where(e => e.CourseID == courseId && e.Status == status && e.EnrollmentID_Ref == null)
                .ToListAsync();
        }

        //open/closed course sessions
        public async Task<IEnumerable<CourseEnrollment>> GetSessionsByCourseAsync(int courseId, string status)
        {
            return await _context.CourseEnrollments
                .Where(e => e.CourseID == courseId
                    && e.Status == status
                    && e.ChildID == null
                    && e.EnrollmentID_Ref == null)
                .OrderBy(e => e.ScheduledAt) // Sort by ScheduledAt ascending
                .ToListAsync();
        }


        //Only return upcoming sessions to delete or edit 
        public async Task<IEnumerable<CourseEnrollment>> GetAllUpcomingSessionsByCourseAsync(int courseId)
        {
            var torontoNow = DateTime.UtcNow;
            return await _context.CourseEnrollments
                
                .Where(e => e.CourseID == courseId && e.Child==null && e.ScheduledAt >= torontoNow)
                .OrderBy(e => e.ScheduledAt) // Sort by ScheduledAt ascending
                .ToListAsync();
        }

        public async Task<IEnumerable<CourseEnrollment>> GetAllPastSessionsByCourseAsync(int courseId)
        {
            var torontoNow = DateTime.UtcNow;
            return await _context.CourseEnrollments

                .Where(e => e.CourseID == courseId && e.Child == null && e.ScheduledAt < torontoNow)
                .OrderBy(e => e.ScheduledAt) // Sort by ScheduledAt ascending
                .ToListAsync();
        }


        //Only return List of Upcoming Session IDs in a course that are registered 
        public async Task<List<int?>> GetRegisteredUpcomingSessionsByCourseAsync(int courseId)
        {
            var torontoNow = DateTime.UtcNow;
            return await _context.CourseEnrollments
                .Where(e => e.CourseID == courseId && e.ChildID != null && e.ScheduledAt >= torontoNow)
                .OrderBy(e => e.ScheduledAt) // Sort by ScheduledAt ascending
                .Select(e => e.EnrollmentID_Ref)
                .ToListAsync();
        }

        public async Task<IReadOnlyList<CourseScheduleNotificationRecipient>>
            GetScheduleNotificationRecipientsAsync(int masterSessionId)
        {
            return await _context.CourseEnrollments
                .AsNoTracking()
                .Where(enrollment =>
                    enrollment.EnrollmentID_Ref == masterSessionId
                    && enrollment.ChildID != null
                    && enrollment.Status != "Deleted")
                .Select(enrollment => new CourseScheduleNotificationRecipient(
                    enrollment.Child.Name,
                    enrollment.Child.User.Email))
                .ToListAsync();
        }

        public Task<CourseScheduleNotificationRecipient?>
            GetPrivateRegistrationNotificationRecipientAsync(int rootEnrollmentId)
        {
            return _context.CourseEnrollments
                .AsNoTracking()
                .Where(enrollment =>
                    enrollment.EnrollmentID == rootEnrollmentId
                    && enrollment.EnrollmentID_Ref == null
                    && enrollment.ChildID != null)
                .Select(enrollment => new CourseScheduleNotificationRecipient(
                    enrollment.Child.Name,
                    enrollment.Child.User.Email))
                .SingleOrDefaultAsync();
        }

        //return a list of ChildIDs where at least one course enrollment session has Status == "RequestToLeave":
        public async Task<List<int?>> GetChildrenWithRequestToLeaveAsync()
        {
            return await _context.CourseEnrollments
                .Where(e => e.EnrollmentID_Ref != null && e.Status == "RequestToLeave")
                .Select(e => e.ChildID)
                .Distinct()
                .ToListAsync();
        }


       


        //Here's how you can create a method to return a list of children who:
        //Have a group course session(EnrollmentID_Ref != null)
        //Status is "Registered"
        //ParentNote is not null or empty(indicating a concern about the scheduled time)
        public async Task<List<int?>> GetChildrenWithScheduleConcernsAsync()
        {
            return await _context.CourseEnrollments
                .Where(e =>
                    e.EnrollmentID_Ref != null &&
                    e.Status == "Registered" &&
                    !string.IsNullOrEmpty(e.ParentNote))
                .Select(e => e.ChildID)
                .Distinct()
                .ToListAsync();
        }


        public async Task<List<int>> GetEnrollmentsWithScheduleConcernsAsync()
        {
           
            return await _context.CourseEnrollments
                .Where(e => e.ScheduledAt == null &&
                    _context.CourseEnrollments.Any(f =>
                        f.EnrollmentID_Ref != null &&
                        f.Status == "Registered" &&
                        !string.IsNullOrEmpty(f.ParentNote) &&
                        f.CourseID == e.CourseID &&
                        f.ChildID == e.ChildID))
                .Select(e => e.EnrollmentID)
                .Distinct()
                .ToListAsync();
        }

        //This is for staff to get all children who have either a request to leave or a concern about their schedule
        public async Task<List<int?>> GetChildrenWithRequestsOrConcernsAsync()
        {
            var requestToLeaveChildren = await GetChildrenWithRequestToLeaveAsync();
            var scheduleConcernChildren = await GetChildrenWithScheduleConcernsAsync();

            // Combine both lists and eliminate duplicates
            var combined = requestToLeaveChildren
                .Union(scheduleConcernChildren)
                .ToList();

            return combined;
        }



        //For Group Courses Set children's sessions to be completed when it's finished
        public async Task UpdateChildCompletedSessionsAsync(int courseId)
        {
           
            DateTime now = DateTime.UtcNow;

           //Get all sessions of the course, which Status is 'Scheduled'
            var sessionsToUpdate = await _context.CourseEnrollments
                .Include(e=>e.Course)
                .Where(e => e.CourseID == courseId
                            && e.Course.CourseType == "Group"
                            && e.Status == "Scheduled"
                            && e.ScheduledAt!=null
                            && e.ScheduledHours != null
                            && ((DateTime)e.ScheduledAt).AddHours((double)e.ScheduledHours) <= now)
                .ToListAsync();

            // Update Status
            foreach (var session in sessionsToUpdate)
            {
                session.Status = "Completed";
                session.ActualHours = session.ScheduledHours; // Assuming actual hours are the same as scheduled hours when completed
            }

            await _context.SaveChangesAsync();
        }



        //For Group Courses Set children's sessions to be completed when it's finished
        public async Task UpdateChildCompletedSessionsAsync(AppDbContext dbContext, int courseId, CancellationToken cancellationToken)
        {

            DateTime now = DateTime.UtcNow;

            //Get all sessions of the course, which Status is 'Scheduled'
            var sessionsToUpdate = await dbContext.CourseEnrollments
                .Include(e => e.Course)
                .Where(e => e.CourseID == courseId
                            && e.Course.CourseType == "Group"
                            && e.Status == "Scheduled"
                            && e.ScheduledAt != null
                            && e.ScheduledHours != null
                            && ((DateTime)e.ScheduledAt).AddHours((double)e.ScheduledHours) <= now)
                .ToListAsync(cancellationToken);

            // Update Status
            foreach (var session in sessionsToUpdate)
            {
                session.Status = "Completed";
                session.ActualHours = session.ScheduledHours; // Assuming actual hours are the same as scheduled hours when completed
            }

            await dbContext.SaveChangesAsync(cancellationToken);
        }

        // For fixed-session private courses, complete each scheduled session after it ends.
        // EnrollmentID_Ref keeps the session associated with the specific registration period.
        public async Task UpdatePrivateCompletedSessionsAsync(AppDbContext dbContext, CancellationToken cancellationToken)
        {
            DateTime now = DateTime.UtcNow;

            var sessionsToUpdate = await dbContext.CourseEnrollments
                .Include(e => e.Course)
                .Where(e => e.Course.CourseType == "Private"
                            && e.Course.SessionCount != null
                            && e.EnrollmentID_Ref != null
                            && e.Status == "Scheduled"
                            && e.ScheduledAt != null
                            && e.ScheduledHours != null
                            && e.ScheduledAt.Value.AddHours((double)e.ScheduledHours.Value) <= now)
                .ToListAsync(cancellationToken);

            var sessionIds = sessionsToUpdate
                .Select(session => session.EnrollmentID)
                .ToList();

            var existingIncomeEnrollmentIds = sessionIds.Count == 0
                ? new HashSet<int>()
                : (await dbContext.CoachIncomes
                    .Where(income => sessionIds.Contains(income.EnrollmentID))
                    .Select(income => income.EnrollmentID)
                    .ToListAsync(cancellationToken))
                    .ToHashSet();

            foreach (var session in sessionsToUpdate)
            {
                session.Status = "Completed";
                session.ActualHours = session.ScheduledHours;

                if (!existingIncomeEnrollmentIds.Contains(session.EnrollmentID)
                    && session.Course.CoachID.HasValue)
                {
                    dbContext.CoachIncomes.Add(new CoachIncome
                    {
                        CoachID = session.Course.CoachID.Value,
                        CourseID = session.CourseID,
                        EnrollmentID = session.EnrollmentID,
                        CreatedDate = now,
                        CreatedBy = 0
                    });

                    existingIncomeEnrollmentIds.Add(session.EnrollmentID);
                }
            }

            if (sessionsToUpdate.Count > 0)
            {
                await dbContext.SaveChangesAsync(cancellationToken);
            }
        }

        public async Task CancelUnconfirmedGroupRegistrationsAsync(
            AppDbContext dbContext,
            CancellationToken cancellationToken)
        {
            var now = DateTime.UtcNow;
            const string cancellationNote =
                "Automatically canceled because the registration was not confirmed before the first session date.";

            var groupSessions = await dbContext.CourseEnrollments
                .Where(enrollment =>
                    enrollment.Course.CourseType == "Group"
                    && enrollment.ChildID == null
                    && enrollment.EnrollmentID_Ref == null
                    && enrollment.ScheduledAt.HasValue
                    && enrollment.Status != "Canceled"
                    && enrollment.Status != "Deleted")
                .Select(enrollment => new
                {
                    enrollment.CourseID,
                    ScheduledAt = enrollment.ScheduledAt!.Value,
                    enrollment.ScheduledLocalTime,
                    enrollment.ScheduledTimeZoneId
                })
                .ToListAsync(cancellationToken);

            var courseIdsPastConfirmationDeadline = groupSessions
                .GroupBy(session => session.CourseID)
                .Select(group => group.OrderBy(session => session.ScheduledAt).First())
                .Where(firstSession => GetCancellationDeadlineUtc(
                    firstSession.ScheduledAt,
                    firstSession.ScheduledLocalTime,
                    firstSession.ScheduledTimeZoneId) <= now)
                .Select(session => session.CourseID)
                .ToList();

            if (courseIdsPastConfirmationDeadline.Count == 0)
                return;

            var rootsToCancel = await dbContext.CourseEnrollments
                .Where(enrollment =>
                    courseIdsPastConfirmationDeadline.Contains(enrollment.CourseID)
                    && enrollment.EnrollmentID_Ref == null
                    && enrollment.ChildID != null
                    && enrollment.ScheduledAt == null
                    && enrollment.Status == "Registered")
                .ToListAsync(cancellationToken);

            if (rootsToCancel.Count == 0)
                return;

            var registrationKeys = rootsToCancel
                .Select(root => (root.CourseID, ChildID: root.ChildID!.Value))
                .ToHashSet();
            var affectedCourseIds = registrationKeys
                .Select(registration => registration.CourseID)
                .Distinct()
                .ToList();
            var affectedChildIds = registrationKeys
                .Select(registration => registration.ChildID)
                .Distinct()
                .ToList();

            var possibleChildSessions = await dbContext.CourseEnrollments
                .Where(enrollment =>
                    affectedCourseIds.Contains(enrollment.CourseID)
                    && enrollment.ChildID.HasValue
                    && affectedChildIds.Contains(enrollment.ChildID.Value)
                    && enrollment.EnrollmentID_Ref != null
                    && enrollment.Status != "Canceled"
                    && enrollment.Status != "Deleted"
                    && enrollment.Status != "Completed")
                .ToListAsync(cancellationToken);

            var childSessionsToCancel = possibleChildSessions
                .Where(session => registrationKeys.Contains(
                    (session.CourseID, session.ChildID!.Value)))
                .ToList();

            foreach (var root in rootsToCancel)
            {
                root.Status = "Canceled";
                root.StaffNote = cancellationNote;
                root.UpdatedDate = now;
            }

            foreach (var session in childSessionsToCancel)
            {
                session.Status = "Canceled";
                session.StaffNote = cancellationNote;
                session.UpdatedDate = now;
            }

            await dbContext.SaveChangesAsync(cancellationToken);

            static DateTime GetCancellationDeadlineUtc(
                DateTime scheduledAtUtc,
                DateTime? scheduledLocalTime,
                string? timeZoneId) =>
                GetGroupRegistrationConfirmationDeadlineUtc(
                    scheduledAtUtc,
                    scheduledLocalTime,
                    timeZoneId);
        }

        internal static DateTime GetGroupRegistrationConfirmationDeadlineUtc(
            DateTime scheduledAtUtc,
            DateTime? scheduledLocalTime,
            string? timeZoneId)
        {
            if (scheduledLocalTime.HasValue
                && !string.IsNullOrWhiteSpace(timeZoneId)
                && TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId, out var zone))
            {
                var localDeadline = DateTime.SpecifyKind(
                    scheduledLocalTime.Value.Date,
                    DateTimeKind.Unspecified);

                if (!zone.IsInvalidTime(localDeadline))
                    return TimeZoneInfo.ConvertTimeToUtc(localDeadline, zone);
            }

            // Legacy sessions may not have local-time metadata.
            return DateTime.SpecifyKind(scheduledAtUtc.Date, DateTimeKind.Utc);
        }




        public async Task<bool> UpdateCourseEnrollmentStatusToConfirmedAsync(int enrollmentID)
        {

            // Find the activity enrollment record by ID
            var enrollment = await _context.CourseEnrollments
                .Include(e => e.Course)
                .FirstOrDefaultAsync(e => e.EnrollmentID == enrollmentID);

            if (enrollment == null)
            {
                return false; // Enrollment not found
            }

            enrollment.Status = "Confirmed";
            enrollment.UpdatedDate = DateTime.UtcNow;

            if (enrollment.EnrollmentID_Ref == null
                && string.Equals(enrollment.Course.CourseType, "Private", StringComparison.OrdinalIgnoreCase)
                && string.Equals(enrollment.Course.PrivateSchedulingMode, "Staff", StringComparison.OrdinalIgnoreCase))
            {
                var registeredSessions = await _context.CourseEnrollments
                    .Where(session =>
                        session.EnrollmentID_Ref == enrollment.EnrollmentID
                        && session.Status == "Registered")
                    .ToListAsync();

                foreach (var session in registeredSessions)
                {
                    session.Status = "Scheduled";
                    session.UpdatedDate = DateTime.UtcNow;
                }
            }

            // Update the record in the database
            _context.CourseEnrollments.Update(enrollment);

            // Save changes
            var result = await _context.SaveChangesAsync();

            // Return true if at least one record was affected
            return result > 0;
        }

        public async Task<PaidCourseConfirmationResult> ConfirmPaidCourseRegistrationAsync(
            int enrollmentId,
            int childId)
        {
            await using var transaction = await _context.Database.BeginTransactionAsync();

            var registration = await _context.CourseEnrollments
                .Include(enrollment => enrollment.Course)
                .FirstOrDefaultAsync(enrollment =>
                    enrollment.EnrollmentID == enrollmentId
                    && enrollment.ChildID == childId
                    && enrollment.EnrollmentID_Ref == null);

            if (registration == null)
                return PaidCourseConfirmationResult.RegistrationNotFound;

            if (!string.Equals(registration.Status, "Registered", StringComparison.Ordinal))
                return PaidCourseConfirmationResult.RegistrationNotPending;

            var isPaid = await _context.Fees.AnyAsync(fee =>
                fee.CourseEnrollmentID == enrollmentId && fee.IsPaid);

            if (!isPaid)
                return PaidCourseConfirmationResult.FeeNotPaid;

            registration.Status = "Confirmed";
            registration.UpdatedDate = DateTime.UtcNow;

            if (string.Equals(registration.Course.CourseType, "Group", StringComparison.OrdinalIgnoreCase))
            {
                var registeredSessions = await _context.CourseEnrollments
                    .Where(enrollment =>
                        enrollment.ChildID == childId
                        && enrollment.CourseID == registration.CourseID
                        && enrollment.EnrollmentID_Ref != null
                        && enrollment.Status == "Registered")
                    .ToListAsync();

                foreach (var session in registeredSessions)
                {
                    session.Status = "Scheduled";
                    session.UpdatedDate = DateTime.UtcNow;
                }
            }
            else if (string.Equals(registration.Course.CourseType, "Private", StringComparison.OrdinalIgnoreCase)
                && string.Equals(registration.Course.PrivateSchedulingMode, "Staff", StringComparison.OrdinalIgnoreCase))
            {
                var registeredSessions = await _context.CourseEnrollments
                    .Where(session =>
                        session.EnrollmentID_Ref == registration.EnrollmentID
                        && session.Status == "Registered")
                    .ToListAsync();

                foreach (var session in registeredSessions)
                {
                    session.Status = "Scheduled";
                    session.UpdatedDate = DateTime.UtcNow;
                }
            }

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
            return PaidCourseConfirmationResult.Success;
        }


       



        //For Group Courses, Set sessions to be completed when it's finished
        public async Task UpdateCompletedSessionsAsync(int courseId)
        {

            var torontoNow = DateTime.UtcNow;

            //Get all sessions of the group course, which Status is 'Scheduled'
            var sessionsToUpdate = await _context.CourseEnrollments
                .Include(e => e.Course)
                //.ThenInclude(c => c.Coach)
                .Where(e => e.CourseID == courseId
                            && (e.Course.CourseType == "Group")
                            && (e.Status == "Open" || e.Status == "Closed")
                            && e.ScheduledAt != null
                            && e.ScheduledHours != null
                            && ((DateTime)e.ScheduledAt).AddHours((double)e.ScheduledHours) <= torontoNow)
                .ToListAsync();

            // Update Status
            foreach (var session in sessionsToUpdate)
            {
                session.Status = "Completed";
                session.ActualHours = session.ScheduledHours; // Assuming actual hours are the same as scheduled hours when completed

                //Add coach hours for this session to CoachIncome table
                var incomeEntry = new CoachIncome
                {
                    CoachID = (int)session.Course.CoachID,
                    CourseID = session.CourseID,
                    EnrollmentID = session.EnrollmentID,
                    //IncomeChange = incomeForThisSession,
                    //Income = newIncome,
                    CreatedDate = DateTime.UtcNow,
                    CreatedBy = 0
                };

                _context.CoachIncomes.Add(incomeEntry);
                //await _context.SaveChangesAsync();
            }

            await _context.SaveChangesAsync();
        }



        //For Group Courses, Set sessions to be completed when it's finished
        public async Task UpdateCompletedSessionsAsync(AppDbContext dbContext, int courseId, CancellationToken cancellationToken)
        {

            var torontoNow = DateTime.UtcNow;

            //Get all sessions of the group course, which Status is 'Scheduled'
            var sessionsToUpdate = await dbContext.CourseEnrollments
                .Include(e => e.Course)
                //.ThenInclude(c => c.Coach)
                .Where(e => e.CourseID == courseId
                            && (e.Course.CourseType == "Group")
                            && (e.Status == "Open" || e.Status == "Closed")
                            && e.ScheduledAt != null
                            && e.ScheduledHours != null
                            && ((DateTime)e.ScheduledAt).AddHours((double)e.ScheduledHours) <= torontoNow)
                .ToListAsync(cancellationToken);

            // Update Status
            foreach (var session in sessionsToUpdate)
            {
                session.Status = "Completed";
                session.ActualHours = session.ScheduledHours; // Assuming actual hours are the same as scheduled hours when completed

                //Add coach hours for this session to CoachIncome table
                var incomeEntry = new CoachIncome
                {
                    CoachID = (int)session.Course.CoachID,
                    CourseID = session.CourseID,
                    EnrollmentID = session.EnrollmentID,
                    //IncomeChange = incomeForThisSession,
                    //Income = newIncome,
                    CreatedDate = DateTime.UtcNow,
                    CreatedBy = 0
                };

                dbContext.CoachIncomes.Add(incomeEntry);
                //await _context.SaveChangesAsync();
            }

            await dbContext.SaveChangesAsync(cancellationToken);
        }


        //Set all registration related to a enrollmentId to be Cancled.
        public async Task UpdateChildCanceledSessionsAsync(int enrollmentId, string staffNote)
        {



            //Get all registered sessions of the course session, which Status is 'Scheduled' or 'Registered'
            var sessionsToUpdate = await _context.CourseEnrollments
                .Where(e => e.EnrollmentID_Ref == enrollmentId
                            && (e.Status == "Scheduled" || e.Status == "Registered")
                            && e.ScheduledAt != null
                            && e.ScheduledHours != null)
                .ToListAsync();

            // Update Status
            foreach (var session in sessionsToUpdate)
            {
                session.Status = "Canceled";
                session.StaffNote = staffNote;
            }

            await _context.SaveChangesAsync();
        }

        public async Task<bool> CancelSessionAndChildRegistrationsAsync(CourseEnrollment session, string? staffNote)
        {
            var childRegistrations = await _context.CourseEnrollments
                .Where(e => e.EnrollmentID_Ref == session.EnrollmentID
                            && e.ChildID != null
                            && e.Status != "Canceled"
                            && e.Status != "Deleted"
                            && e.Status != "Completed")
                .ToListAsync();

            session.Status = "Canceled";
            session.StaffNote = staffNote;

            foreach (var registration in childRegistrations)
            {
                registration.Status = "Canceled";
                registration.StaffNote = staffNote;
            }

            _context.CourseEnrollments.Update(session);
            return await _context.SaveChangesAsync() > 0;
        }



        public async Task<bool> UpdateCompletedCoursesAsync()
        {
            var updated = false;

            // Step 1: Get all root course enrollments for private and group courses (not per-session enrollments)
            var rootEnrollments = await _context.CourseEnrollments
                .Include(e => e.Course)
                .Where(e =>
                    e.Status == "Confirmed" &&
                    e.EnrollmentID_Ref == null &&
                    e.ScheduledAt == null &&
                    e.Course.SessionCount != null)
                .ToListAsync();
            //Step 2: Get all Completed sessions for all root course, check completed count
            foreach (var root in rootEnrollments)
            {
                int completedSessions = await _context.CourseEnrollments
                    .Where(c =>
                        (root.Course.CourseType == "Private"
                            ? c.EnrollmentID_Ref == root.EnrollmentID
                            : c.ChildID == root.ChildID &&
                              c.CourseID == root.CourseID &&
                              c.EnrollmentID_Ref != null) &&
                        c.Status == "Completed") // We only want to change "registered" sessions to "Completed"
                    .CountAsync();

                //if completed count equal to session count
                if (completedSessions == root.Course.SessionCount)
                {
                    //Step 3: Fetch those registered sessions to update them

                    //var registrationToUpdate = await _context.CourseEnrollments
                    //    .Where(c =>
                    //        c.ChildID == root.ChildID &&
                    //        c.CourseID == root.CourseID &&
                    //        c.EnrollmentID_Ref == null &&
                    //        c.ScheduledAt == null &&
                    //        c.Status == "Registered")
                    //    .ToListAsync();

                    //foreach (var registration in registrationToUpdate)
                    //{
                    //    registration.Status = "Completed";
                    //}

                    root.Status = "Completed";

                    updated = true;
                }
            }

            if (updated)
            {
                await _context.SaveChangesAsync();
            }

            return updated;
        }




        public async Task<bool> UpdateCompletedCoursesAsync(AppDbContext dbContext, CancellationToken cancellationToken)
        {
            var updated = false;

            // A Group course becomes Completed only when the number of completed
            // master sessions exactly matches the total number of master
            // sessions. Canceled and Deleted sessions do not count as completed.
            var groupCoursesToDeactivate = await dbContext.Courses
                .Where(c => c.CourseType == "Group" && c.CourseStatus != "Completed")
                .Where(c => dbContext.CourseEnrollments.Count(e =>
                    e.CourseID == c.CourseID &&
                    e.EnrollmentID_Ref == null &&
                    e.ScheduledAt != null) > 0)
                .Where(c => dbContext.CourseEnrollments.Count(e =>
                    e.CourseID == c.CourseID &&
                    e.EnrollmentID_Ref == null &&
                    e.ScheduledAt != null &&
                    e.Status == "Completed") ==
                    dbContext.CourseEnrollments.Count(e =>
                    e.CourseID == c.CourseID &&
                    e.EnrollmentID_Ref == null &&
                    e.ScheduledAt != null))
                .ToListAsync(cancellationToken);

            foreach (var course in groupCoursesToDeactivate)
            {
                course.IsActive = false;
                course.CourseStatus = "Completed";
                course.UpdatedDate = DateTime.UtcNow;
                updated = true;
            }

            // Step 1: Get all root course enrollments for private and group courses (not per-session enrollments)
            var rootEnrollments = await dbContext.CourseEnrollments
                .Include(e => e.Course)
                .Where(e =>
                    e.Status == "Confirmed" &&
                    e.EnrollmentID_Ref == null &&
                    e.ScheduledAt == null &&
                    e.Course.SessionCount != null)
                .ToListAsync(cancellationToken);
            //Step 2: Get all Completed sessions for all root course, check completed count
            foreach (var root in rootEnrollments)
            {
                int completedSessions = await dbContext.CourseEnrollments
                    .Where(c =>
                        (root.Course.CourseType == "Private"
                            ? c.EnrollmentID_Ref == root.EnrollmentID
                            : c.ChildID == root.ChildID &&
                              c.CourseID == root.CourseID &&
                              c.EnrollmentID_Ref != null) &&
                        c.Status == "Completed") // We only want to change "registered" sessions to "Completed"
                    .CountAsync(cancellationToken);

                //if completed count equal to session count
                if (completedSessions == root.Course.SessionCount)
                {
                    //Step 3: Fetch those registered sessions to update them

                    //var registrationToUpdate = await _context.CourseEnrollments
                    //    .Where(c =>
                    //        c.ChildID == root.ChildID &&
                    //        c.CourseID == root.CourseID &&
                    //        c.EnrollmentID_Ref == null &&
                    //        c.ScheduledAt == null &&
                    //        c.Status == "Registered")
                    //    .ToListAsync();

                    //foreach (var registration in registrationToUpdate)
                    //{
                    //    registration.Status = "Completed";
                    //}

                    root.Status = "Completed";

                    updated = true;
                }
            }

            if (updated)
            {
                await dbContext.SaveChangesAsync(cancellationToken);
            }

            return updated;
        }



        //public async Task<bool> UpdateCourseStatusToConfirmedAsync(int enrollmentID)
        //{

        //    // Find the activity enrollment record by ID
        //    var enrollment = await _context.CourseEnrollments
        //        .FirstOrDefaultAsync(e => e.EnrollmentID == enrollmentID);

        //    if (enrollment == null)
        //    {
        //        return false; // Enrollment not found
        //    }

        //    // Update status to "Scheduled"
        //    enrollment.Status = "Scheduled";

        //    // Update the record in the database
        //    _context.CourseEnrollments.Update(enrollment);

        //    // Save changes
        //    var result = await _context.SaveChangesAsync();

        //    // Return true if at least one record was affected
        //    return result > 0;
        //}



        public async Task<IEnumerable<PrivateCourseEnrollmentViewModel>> GetPrivateEnrollmentsViewByChildAsync(int childId, String status)
        {

            return await _context.CourseEnrollments
           .Include(e => e.Course)
           .Where(e => e.ChildID == childId && e.Status == status && e.ScheduledAt == null && e.Course.CourseType == "Private") //Only root private course registrations
           .Select(e => new PrivateCourseEnrollmentViewModel
           {

               CourseID = e.CourseID,

               ChildID = e.ChildID,
               EnrollmentID = e.EnrollmentID,

               Title = e.Course.Title,
               //Address = e.Activity.Address,
               //ScheduledAt = e.Activity.ScheduledAt,
               Description = e.Course.Description,
               SessionCount = e.Course.SessionCount,
               SessionCost = e.Course.SessionCost,
               HourlyCost = e.Course.HourlyCost,
               Status = e.Status,

               TotalCost = _context.Fees
                        .Where(f => f.CourseEnrollmentID == e.EnrollmentID)
                        .Select(f => f.TotalCost)
                        .FirstOrDefault(),
               PaymentDescription = _context.Fees
                        .Where(f => f.CourseEnrollmentID == e.EnrollmentID)
                        .Select(f => f.Description)
                        .FirstOrDefault(),
               PaymentModel = _context.Fees
                        .Where(f => f.CourseEnrollmentID == e.EnrollmentID)
                        .Select(f => f.PaymentModel)
                        .FirstOrDefault()
           })
           .OrderBy(e => e.EnrollmentID)
           .ToListAsync();



        }



        public async Task<IEnumerable<CalendarSchedule>> GetCoachSchedulesAsync(int coachId)
        {
            var sessions = await _context.CourseEnrollments
                .Where(e => e.Course.CoachID == coachId)
                .Where(e => e.ScheduledAt != null && e.Status!="Deleted" && e.Child != null)
                .Include(e => e.Course)
                .Include(e => e.Child)
                .ToListAsync();

            return sessions.Select(e => new CalendarSchedule
            {
                Title = $"{e.Child.Name}",
                Start = e.ScheduledAt.Value,
                End = e.ActualHours != null
                    ? e.ScheduledAt.Value.AddHours((double)e.ActualHours.Value)
                    : e.ScheduledAt.Value.AddHours((double)(e.ScheduledHours ?? 0)),
                Type = "Course",
                Status = e.ActualHours != null ? "Completed" : "Scheduled",
                Color = e.ActualHours != null ? "#28a745" : "#0d6efd" // 绿 / 蓝
            }).ToList();
        }




        public async Task<IEnumerable<CalendarSchedule>> UpdateCoachSchedulesAsync(int coachId)
        {
            var sessions = await _context.CourseEnrollments
                .Where(e => e.Course.CoachID == coachId)
                .Where(e => e.ScheduledAt != null)
                .Include(e => e.Course)
                .Include(e => e.Child)
                .ToListAsync();

            return sessions.Select(e => new CalendarSchedule
            {
                Title = $"{e.Child.Name}",
                Start = e.ScheduledAt.Value,
                End = e.ActualHours != null
                    ? e.ScheduledAt.Value.AddHours((double)e.ActualHours.Value)
                    : e.ScheduledAt.Value.AddHours((double)(e.ScheduledHours ?? 0)),
                Status = e.ActualHours != null ? "Completed" : "Scheduled",
                Color = e.ActualHours != null ? "#28a745" : "#0d6efd" // 绿 / 蓝
            }).ToList();
        }



        public async Task<bool> UpdateCoachSchedule(UpdateCoachScheduleViewModel vm)
        {
            var schedule = _context.CourseEnrollments.FirstOrDefault(e => e.EnrollmentID == vm.EnrollmentId);

            if (schedule == null)
                return false;
            else
            {
                //schedule.ScheduledAt = DateTime.Parse(vm.ScheduledAt);
                schedule.Location = vm.Location;
                schedule.CoachNote = vm.CoachNote?.Trim();
                await _context.SaveChangesAsync();
                return true;
            }
        }


        public async Task<IEnumerable<Child>> GetChildrenByCourseAsync(int courseId)
        {
            var childIds = await _context.CourseEnrollments
                .Where(e => e.CourseID == courseId && e.ChildID != null)
                .Select(e => e.ChildID.Value)
                .Distinct()
                .ToListAsync();

            return await _context.Children
                .Where(c => childIds.Contains(c.ChildID))
                .ToListAsync();



        }


        public async Task<IEnumerable<CourseEnrollmentData>> GetSessionsDataByCourseAsyn(int courseId)
        {
            return await _context.CourseEnrollments
            .Where(e => e.CourseID == courseId && e.ChildID!= null && e.ScheduledAt!= null)
            .OrderBy(e => e.ScheduledAt)
            .Select(e => new CourseEnrollmentData
            {
                ScheduledAt = e.ScheduledAt.Value,
                ChildID = e.ChildID,
                Status = e.Status,
                CoachNote = e.CoachNote
            }).ToListAsync();

        }

        public async Task<bool> UpdateCoachNoteForAttendanceSessionAsync(int courseId, DateTime scheduledAt, string? coachNote)
        {
            var sessions = await _context.CourseEnrollments
                .Where(e => e.CourseID == courseId && e.ScheduledAt == scheduledAt)
                .ToListAsync();

            if (sessions.Count == 0)
                return false;

            var normalizedNote = string.IsNullOrWhiteSpace(coachNote) ? null : coachNote.Trim();
            foreach (var session in sessions)
            {
                session.CoachNote = normalizedNote;
                session.UpdatedDate = DateTime.UtcNow;
            }

            return await _context.SaveChangesAsync() > 0;
        }


        //Reporting methods
        public List<StudentCourseCountDto> GetTopStudents()
        {
            return _context.CourseEnrollments
             .Where(e => e.ChildID != null
                         && (e.Status == "Completed" || e.Status == "Confirmed")
                         && e.ScheduledAt == null)
             .GroupBy(e => new { e.ChildID, e.Child.Name })
             .Select(g => new StudentCourseCountDto
             {
                 ChildId = (int)g.Key.ChildID,
                 Name = g.Key.Name,
                 Count = g.Select(x => x.CourseID).Distinct().Count()
             })
             .OrderByDescending(x => x.Count)
             .Take(10)
             .ToList();
        }

        public List<CourseDto> GetCoursesByStudent(int childId)
        {
            return _context.CourseEnrollments
                .Where(e => e.ChildID == childId)
                .Select(e => new CourseDto
                {
                    CourseName = e.Course.Title
                })
                .Distinct()
                .ToList();
        }




    }
}
