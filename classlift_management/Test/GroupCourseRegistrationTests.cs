using Core.Contexts;
using Core.Models;
using Core.Repositories;
using Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Test;

public class GroupCourseRegistrationTests
{
    [TestCase(1, "finish setting up all course sessions")]
    [TestCase(3, "inconsistent session data")]
    public async Task RegistrationIsBlockedWhenConfiguredSessionCountDoesNotMatch(
        int configuredSessionCount,
        string expectedMessage)
    {
        await using var context = CreateContext();
        var data = await SeedCourseAsync(context, configuredSessionCount, hasCompletedSession: false);
        var service = CreateService(context);

        var exception = Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await service.AddRegisteredEnrollmentAsync(
                data.Child.ChildID,
                data.Course.CourseID,
                scheduledHours: 0,
                status: "Registered",
                data.Staff));

        Assert.Multiple(() =>
        {
            Assert.That(exception!.Message, Does.Contain(expectedMessage));
            Assert.That(context.CourseEnrollments.Count(), Is.EqualTo(configuredSessionCount));
            Assert.That(context.CourseEnrollments.Any(e => e.ChildID == data.Child.ChildID), Is.False);
        });
    }

    [TestCase(1)]
    [TestCase(2)]
    public async Task RegistrationSucceedsWhenCourseIsOpen(int configuredSessionCount)
    {
        await using var context = CreateContext();
        var data = await SeedCourseAsync(context, configuredSessionCount);
        var service = CreateService(context);

        var enrollmentId = await service.AddRegisteredEnrollmentAsync(
            data.Child.ChildID,
            data.Course.CourseID,
            scheduledHours: 0,
            status: "Registered",
            data.Staff);

        var registration = await context.CourseEnrollments.FindAsync(enrollmentId);
        Assert.Multiple(() =>
        {
            Assert.That(registration, Is.Not.Null);
            Assert.That(registration!.ChildID, Is.EqualTo(data.Child.ChildID));
            Assert.That(registration.EnrollmentID_Ref, Is.Null);
            Assert.That(registration.Status, Is.EqualTo("Registered"));
        });
    }

    [TestCase("Completed")]
    [TestCase("Inactive")]
    [TestCase("Active")]
    public async Task UnavailableGroupCourseCannotBeSelectedOrRegistered(string courseStatus)
    {
        await using var context = CreateContext();
        var data = await SeedCourseAsync(context, configuredSessionCount: 2);
        data.Course.CourseStatus = courseStatus;
        data.Course.IsActive = false;
        await context.SaveChangesAsync();

        var courseRepository = new CourseRepository(context);
        var choices = await courseRepository.GetActiveCoursesBySpecialtyAsync(data.Course.SpecialtyID);
        var service = CreateService(context);
        var exception = Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await service.AddRegisteredEnrollmentAsync(
                data.Child.ChildID, data.Course.CourseID, 0, "Registered", data.Staff));

        Assert.Multiple(() =>
        {
            Assert.That(choices, Is.Empty);
            Assert.That(exception!.Message, Is.EqualTo("This course is not open for registration."));
            Assert.That(context.CourseEnrollments.Any(e => e.ChildID == data.Child.ChildID), Is.False);
        });
    }

    [TestCase(2, false, false, null, "Active", "Confirmed")]
    [TestCase(1, true, false, null, "Active", "Confirmed")]
    [TestCase(1, true, false, "Canceled", "Active", "Confirmed")]
    [TestCase(3, true, false, null, "Active", "Confirmed")]
    [TestCase(2, true, false, null, "Completed", "Completed")]
    [TestCase(2, true, false, "Canceled", "Completed", "Completed")]
    [TestCase(2, true, false, "Deleted", "Completed", "Completed")]
    [TestCase(2, true, true, null, "Completed", "Completed")]
    public async Task ConfirmedGroupRegistrationsFollowCourseCompletion(
        int scheduledSessionCount,
        bool allMasterSessionsCompleted,
        bool courseAlreadyCompleted,
        string? historicalSessionStatus,
        string expectedCourseStatus,
        string expectedRegistrationStatus)
    {
        await using var context = CreateContext();
        var data = await SeedCourseAsync(context, configuredSessionCount: scheduledSessionCount);
        var masterSessions = await context.CourseEnrollments.ToListAsync();
        if (allMasterSessionsCompleted)
        {
            foreach (var session in masterSessions)
                session.Status = "Completed";
        }

        if (courseAlreadyCompleted)
        {
            data.Course.CourseStatus = "Completed";
            data.Course.IsActive = false;
        }

        if (historicalSessionStatus != null)
        {
            context.CourseEnrollments.Add(new CourseEnrollment
            {
                Course = data.Course,
                ScheduledAt = DateTime.UtcNow,
                Status = historicalSessionStatus
            });
        }

        var registrations = new[] { "Confirmed", "Confirmed", "Registered", "Canceled" }
            .Select(status => new CourseEnrollment
            {
                Course = data.Course,
                Child = new Child { Name = status, City = data.Child.City, User = data.Child.User },
                Status = status
            })
            .ToList();

        var participantSession = new CourseEnrollment
        {
            Course = data.Course,
            Child = registrations[0].Child,
            EnrollmentID_Ref = masterSessions[0].EnrollmentID,
            ScheduledAt = masterSessions[0].ScheduledAt,
            Status = "OnLeave"
        };
        context.CourseEnrollments.AddRange(registrations);
        context.CourseEnrollments.Add(participantSession);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        var repository = new CourseEnrollmentRepository(context);
        await repository.UpdateCompletedCoursesAsync(context, CancellationToken.None);
        context.ChangeTracker.Clear();

        var course = await context.Courses.FindAsync(data.Course.CourseID);
        var registrationIds = registrations.Select(registration => registration.EnrollmentID).ToList();
        var statuses = await context.CourseEnrollments
            .Where(enrollment => registrationIds.Contains(enrollment.EnrollmentID))
            .Select(enrollment => enrollment.Status)
            .ToListAsync();
        var sessionAfterCompletion = await context.CourseEnrollments.FindAsync(participantSession.EnrollmentID);
        var courseRepository = new CourseRepository(context);
        var courseListRow = (await courseRepository.GetAllAsync()).Single();
        var roster = await courseRepository.GetRegistrationRosterAsync(data.Course.CourseID);
        Assert.Multiple(() =>
        {
            Assert.That(course!.CourseStatus, Is.EqualTo(expectedCourseStatus));
            Assert.That(course.IsActive, Is.EqualTo(expectedCourseStatus == "Active"));
            Assert.That(statuses, Is.EquivalentTo(new[]
            {
                expectedRegistrationStatus, expectedRegistrationStatus, "Registered", "Canceled"
            }));
            Assert.That(sessionAfterCompletion!.Status, Is.EqualTo("OnLeave"));
            Assert.That(courseListRow.RegisteredChildrenCount, Is.EqualTo(3));
            Assert.That(roster.Select(participant => participant.Status), Is.EquivalentTo(new[]
            {
                expectedRegistrationStatus, expectedRegistrationStatus, "Registered"
            }));
        });

        Assert.That(await repository.UpdateCompletedCoursesAsync(context, CancellationToken.None), Is.False);
    }

    private static AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"group-course-registration-{Guid.NewGuid()}")
            .Options;
        return new AppDbContext(options);
    }

    private static CourseEnrollmentService CreateService(AppDbContext context) => new(
        new CourseEnrollmentRepository(context),
        new CourseRepository(context),
        new ChildRepository(context),
        new CoachRepository(context));

    private static async Task<(User Staff, Child Child, Course Course)> SeedCourseAsync(
        AppDbContext context,
        int configuredSessionCount,
        bool hasCompletedSession = true)
    {
        var staff = new User
        {
            Id = 1,
            UserName = "staff@example.com",
            Email = "staff@example.com",
            Role = "Staff"
        };
        var family = new User
        {
            Id = 2,
            UserName = "family@example.com",
            Email = "family@example.com",
            Role = "Child"
        };
        var city = new City { CityID = 1, Name = "Toronto", CreatedBy = staff.Id };
        var specialty = new Specialty
        {
            SpecialtyID = 1,
            Title = "Life skills",
            Description = "Life skills",
            CreatedBy = staff.Id
        };
        var child = new Child
        {
            ChildID = 1,
            UserID = family.Id,
            User = family,
            Name = "Jamie",
            CityID = city.CityID,
            City = city
        };
        var course = new Course
        {
            CourseID = 1,
            Title = "Group course",
            CourseType = "Group",
            SessionCount = 2,
            SpecialtyID = specialty.SpecialtyID,
            Specialty = specialty,
            CreatedBy = staff.Id,
            CreatedByUser = staff,
            CreatedDate = DateTime.UtcNow
        };

        context.Users.AddRange(staff, family);
        context.Cities.Add(city);
        context.Specialties.Add(specialty);
        context.Children.Add(child);
        context.Courses.Add(course);

        for (var index = 0; index < configuredSessionCount; index++)
        {
            context.CourseEnrollments.Add(new CourseEnrollment
            {
                CourseID = course.CourseID,
                Course = course,
                Child = null!,
                Status = hasCompletedSession && index == 0 ? "Completed" : "Open",
                ScheduledAt = DateTime.UtcNow.AddDays(index + 1),
                CreatedBy = staff.Id,
                CreatedByUser = staff
            });
        }

        await context.SaveChangesAsync();
        return (staff, child, course);
    }
}
