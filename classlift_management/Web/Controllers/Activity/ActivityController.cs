using Core.Interfaces;
using Core.Models;
using Core.Contexts;
using Core.Services;
using Core.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using System.Data.SqlClient;
using X.PagedList;
using X.PagedList.Extensions;



namespace Web.Controllers.Activity
{
    [Route("Activity")]
    [Web.Filters.RequiresFeature(Core.FeatureCodes.ActivityManagement)]
    public class ActivityController : Controller
    {

        //[ApiController]

        private readonly IActivityService _activityService;
        private readonly IActivityEnrollmentService _activityEnrollmentService;
        private readonly UserManager<Core.Models.User> _userManager;
        private readonly ITimeZoneService _timeZoneService;
        private readonly AppDbContext _db;
        private readonly CurrentTenant _currentTenant;



        public ActivityController(IActivityService activityService, IActivityEnrollmentService activityEnrollmentService, UserManager<Core.Models.User> userManager, ITimeZoneService timeZoneService, AppDbContext db, CurrentTenant currentTenant)
        {
            _activityService = activityService;
            _activityEnrollmentService = activityEnrollmentService;
            _userManager = userManager;
            _timeZoneService = timeZoneService;
            _db = db;
            _currentTenant = currentTenant;
        }

        [Authorize(Roles = "Staff")]
        [HttpGet("Registrations/{activityId:int}")]
        public async Task<IActionResult> Registrations(int activityId)
        {
            var activity = await _activityService.GetAsync(activityId);
            if (activity == null)
                return NotFound();

            var students = await _db.ActivityEnrollments
                .AsNoTracking()
                .Include(e => e.Child)
                .Where(e => e.ActivityID == activityId)
                .OrderBy(e => e.Child.Name)
                .Select(e => new ActivityRegisteredStudentViewModel
                {
                    ChildID = e.ChildID,
                    Name = e.Child.Name,
                    Status = e.Status
                })
                .ToListAsync();

            return View(new ActivityRegistrationsViewModel
            {
                ActivityID = activity.ActivityID,
                ActivityTitle = activity.Title,
                Students = students
            });
        }

        [Authorize(Roles = "Staff")]
        [HttpGet("SessionRegistrations/{activityId:int}/{sessionId:int}")]
        public async Task<IActionResult> SessionRegistrations(int activityId, int sessionId)
        {
            var activity = await _activityService.GetAsync(activityId);
            var session = await _db.ActivitySessions
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.ActivityID == activityId && s.ActivitySessionID == sessionId);

            if (activity == null || session == null)
                return NotFound();

            var students = await _db.ActivityEnrollments
                .AsNoTracking()
                .Include(e => e.Child)
                .Where(e => e.ActivitySessionID == sessionId)
                .OrderBy(e => e.Child.Name)
                .Select(e => new ActivityRegisteredStudentViewModel
                {
                    ChildID = e.ChildID,
                    Name = e.Child.Name,
                    Status = e.Status
                })
                .ToListAsync();

            return View("Registrations", new ActivityRegistrationsViewModel
            {
                ActivityID = activity.ActivityID,
                ActivityTitle = activity.Title,
                ActivitySessionID = session.ActivitySessionID,
                SessionScheduledAt = session.ScheduledAt,
                Students = students
            });
        }


        [Authorize(Roles = "Staff")]
        [HttpGet("ConfirmDelete/{activityId}")]
        public async Task<IActionResult> ConfirmDelete(int activityId)
        {
            // Fetch the staff details from the database
            var activity = await _activityService.GetAsync(activityId);
            if (activity == null)
            {
                return NotFound();
            }

            // Pass the staff details to the Delete.cshtml view
            return View(activity);
        }

        [Authorize(Roles = "Staff")]
        [HttpPost("DeleteConfirmed")]
        public async Task<IActionResult> DeleteConfirmed(int activityId)
        {
            try
            {
                var result = await _activityService.RemoveAsync(activityId);

                if (!result)
                {
                    TempData["ErrorMessage"] = "The activity could not be deleted.";
                    return RedirectToAction("List");
                }

                TempData["SuccessMessage"] = "The activity has been deleted successfully.";
                return RedirectToAction("List"); // Redirect to the course list page
            }
            catch (Exception ex)
            {
                TempData["ErrorMessage"] = $"{ex.Message}";
                return RedirectToAction("List"); // Redirect to the course list page
            }

            // If delete fails, reload the confirmation page


        }



        // GET: Add View
        [Authorize(Roles = "Admin, Staff")]
        [HttpGet("List")]
        //[HttpGet]
        public async Task<IActionResult> List(string sortOrder, int? page)
        {

            ViewData["NameSortParm"] = sortOrder == "name" ? "name_desc" : "name";
            ViewData["AddressSortParm"] = sortOrder == "address" ? "address_desc" : "address";
            ViewData["ScheduleTypeSortParm"] = sortOrder == "scheduleType" ? "scheduleType_desc" : "scheduleType";
            ViewData["StatusSortParm"] = sortOrder == "status" ? "status_desc" : "status";
            ViewData["RegistrationSortParm"] = sortOrder == "registration" ? "registration_desc" : "registration";

            ViewData["CurrentSort"] = sortOrder;

            var activityList = await _activityService.GetAllAsync();

            activityList = sortOrder switch
            {
                "name" => activityList.OrderBy(c => c.Title),
                "name_desc" => activityList.OrderByDescending(c => c.Title),
                "address" => activityList.OrderBy(c => c.Address),
                "address_desc" => activityList.OrderByDescending(c => c.Address),
                "scheduleType" => activityList.OrderBy(c => c.ScheduleType),
                "scheduleType_desc" => activityList.OrderByDescending(c => c.ScheduleType),
                "status" => activityList.OrderBy(c => c.Status),
                "status_desc" => activityList.OrderByDescending(c => c.Status),
                "registration" => activityList.OrderBy(c => c.RegisteredChildrenCount),
                "registration_desc" => activityList.OrderByDescending(c => c.RegisteredChildrenCount),
                _ => activityList.OrderBy(c => c.ScheduledAt) // default
            };

            //return View(activityList); // Ensure there is a corresponding List.cshtml in Views/Staff
            int pageSize = 10;
            int pageNumber = page ?? 1;

            
            return View(activityList.ToPagedList(pageNumber, pageSize));
        }

        //[HttpGet("GetCoachesBySpecialty")]
        //public async Task<IActionResult> GetCoachesBySpecialty(int specialtyId)
        //{
        //    var coaches = await _coachService.GetCoachesBySpecailtyAsync(specialtyId);
        //    return Json(coaches.Select(c => new { c.UserID, c.Name }));
        //}

        //[HttpGet("Add")]
        //public async Task<IActionResult> Add()
        //{
        //    var specialties = await _activityService.GetAllAsync();
        //    ViewBag.SpecialtyList = specialties.Select(s => new SelectListItem
        //    {
        //        Value = s.SpecialtyID.ToString(),
        //        Text = s.Title
        //    }).ToList();

        //    return View();
        //}

        [Authorize(Roles = "Staff")]
        [HttpGet("Add")]
        public async Task<IActionResult> Add()
        {
            var user = await _userManager.GetUserAsync(User);
            SetTimeZoneOptions(user?.TimeZoneId);
            return View();
        }

        [Authorize(Roles = "Staff")]
        [HttpPost("Add")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Add(string? title, string? description, string? address, int? maxCapacity, DateTime? scheduledAt, string? scheduledTimeZoneId, decimal? scheduledHours, decimal? cost, string? status, string? scheduleType, bool? isActive, string? recurrenceFrequency, int? recurrenceCount)
        {
            if (string.IsNullOrWhiteSpace(title)) ModelState.AddModelError("title", "Title is required.");
            if (string.IsNullOrWhiteSpace(description)) ModelState.AddModelError("description", "Description is required.");
            if (string.IsNullOrWhiteSpace(address)) ModelState.AddModelError("address", "Address is required.");
            var ongoing = scheduleType == ActivityScheduleTypes.Ongoing;
            if (!ongoing && (!maxCapacity.HasValue || maxCapacity.Value < 0)) ModelState.AddModelError("maxCapacity", "Max Capacity is required and cannot be negative.");
            if (!ongoing && !scheduledAt.HasValue) ModelState.AddModelError("scheduledAt", "Scheduled Date is required.");
            if (!ongoing && string.IsNullOrWhiteSpace(scheduledTimeZoneId)) ModelState.AddModelError("scheduledTimeZoneId", "Event Time Zone is required.");
            if (!ongoing && (!scheduledHours.HasValue || scheduledHours.Value <= 0)) ModelState.AddModelError("scheduledHours", "Scheduled Hours is required and must be greater than zero.");
            if (!ongoing && (!cost.HasValue || cost.Value < 0)) ModelState.AddModelError("cost", "Cost is required and cannot be negative.");
            if (scheduleType == ActivityScheduleTypes.Recurring && (!recurrenceCount.HasValue || recurrenceCount < 1 || recurrenceCount > 365)) ModelState.AddModelError("recurrenceCount", "Number of Sessions must be between 1 and 365.");
            if (!ongoing && string.IsNullOrWhiteSpace(status)) ModelState.AddModelError("status", "Session status is required.");
            if (!isActive.HasValue) ModelState.AddModelError("isActive", "Please select whether the Activity is active.");

            //createdBy = 1; //temparary set

            if (!ModelState.IsValid)
            {
                SetTimeZoneOptions(scheduledTimeZoneId);
                return View();
            }

            try
            {
                var user = await _userManager.GetUserAsync(User);
                // ScheduleTiming requires a local DateTime for legacy Activity fields.
                // Ongoing series do not use this placeholder; their real schedule lives in ActivitySession.
                ScheduleTiming? timing = null;
                if (!ongoing)
                    timing = CreateTiming(scheduledAt!.Value, scheduledTimeZoneId!);
                var result = await _activityService.AddAsync(title!, description!, address!, scheduleType ?? ActivityScheduleTypes.OneTime, isActive!.Value, timing, scheduledHours, maxCapacity, cost, status, recurrenceFrequency, recurrenceCount, user!);

                if (!result)
                {
                    ModelState.AddModelError(string.Empty, "Failed in adding the activity info.");
                    SetTimeZoneOptions(scheduledTimeZoneId);
                    return View();
                }

                TempData["SuccessMessage"] = "Activity info has been added successfully.";
                return RedirectToAction("List"); // Redirect to the course list page
            }
            catch (Exception ex)
            {

                ModelState.AddModelError(string.Empty, $"{ex.Message}");
                SetTimeZoneOptions(scheduledTimeZoneId);
                return View();
            }


        }

        [Authorize(Roles = "Staff")]
        [HttpPost("{activityId:int}/AddNewSession")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddNewSession(int activityId, DateTime scheduledAt, string scheduledTimeZoneId, decimal scheduledHours, int maxCapacity, decimal cost, string status = "Open")
        {
            try
            {
                var user = await _userManager.GetUserAsync(User);
                var timing = CreateTiming(scheduledAt, scheduledTimeZoneId);
                await _activityService.AddSessionAsync(activityId, timing, scheduledHours, maxCapacity, cost, status, user!.Id);
                TempData["SuccessMessage"] = "New activity session added successfully.";
            }
            catch (Exception ex)
            {
                TempData["ErrorMessage"] = ex.Message;
            }
            return RedirectToAction(nameof(Edit), new { activityId });
        }

        [Authorize(Roles = "Staff")]
        [HttpPost("{activityId:int}/EditSession/{sessionId:int}")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditSession(int activityId, int sessionId, DateTime scheduledAt, string scheduledTimeZoneId, decimal scheduledHours, int maxCapacity, decimal cost, string status)
        {
            var session = await _db.ActivitySessions.FirstOrDefaultAsync(s => s.ActivityID == activityId && s.ActivitySessionID == sessionId);
            if (session == null) return NotFound();
            var timing = CreateTiming(scheduledAt, scheduledTimeZoneId);
            session.ScheduledAt = timing.ScheduledAtUtc;
            session.ScheduledLocalTime = timing.ScheduledLocalTime;
            session.ScheduledTimeZoneId = timing.TimeZoneId;
            session.ScheduledHours = scheduledHours;
            session.MaxCapacity = maxCapacity;
            session.Cost = cost;
            session.Status = status;
            session.UpdatedDate = DateTime.UtcNow;
            await _db.SaveChangesAsync();
            TempData["SuccessMessage"] = "Activity Session updated successfully.";
            return RedirectToAction(nameof(Edit), new { activityId });
        }






        // GET: Edit View
        [Authorize(Roles = "Staff")]
        [HttpGet("Edit/{activityId}")]
        //[HttpGet]
        public async Task<IActionResult> Edit(int activityId)
        {
            // Fetch the staff details from the database
            var activity = await _activityService.GetAsync(activityId);
            if (activity == null)
            {
                return NotFound();
            }

            // Pass the staff details to the Delete.cshtml view
            var user = await _userManager.GetUserAsync(User);
            SetTimeZoneOptions(user?.TimeZoneId);
            ViewBag.HasRegistrations = await _activityService.HasRegistrationsAsync(activityId);
            return View(activity);

        }

        [Authorize(Roles = "Staff")]
        [HttpPost("Edit/{activityId}")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int activityId, string title, string description, string address, string scheduleType, bool isActive)
        {
            try
            {
                var user = await _userManager.GetUserAsync(User);
                var result = await _activityService.UpdateAsync(activityId, title, description, address, scheduleType, isActive, user!);

                if (!result)
                {
                    ModelState.AddModelError(string.Empty, "Failed to update activity information.");
                    var activity = await _activityService.GetAsync(activityId);
                    ViewBag.HasRegistrations = await _activityService.HasRegistrationsAsync(activityId);
                    return View(activity);
                }

                TempData["SuccessMessage"] = "Activity information updated successfully.";
                return RedirectToAction("List");
            }
            catch (Exception ex)
            {
                ModelState.AddModelError(string.Empty, ex.Message);
                var activity = await _activityService.GetAsync(activityId);
                ViewBag.HasRegistrations = await _activityService.HasRegistrationsAsync(activityId);
                return View(activity);
            }
        }

        private async Task RefundCanceledActivityRegistrationsAsync(int activityId, int createdBy)
        {
            var canceledRegistrations = await _db.ActivityEnrollments
                .Include(e => e.Activity)
                .Where(e => e.ActivityID == activityId && e.Status == "Canceled")
                .ToListAsync();

            var registrationIds = canceledRegistrations.Select(e => e.EnrollmentID).ToList();
            var paidFees = await _db.Fees
                .Where(f => f.ActivityEnrollmentID.HasValue
                    && registrationIds.Contains(f.ActivityEnrollmentID.Value)
                    && f.IsPaid
                    && f.TotalCost.HasValue
                    && f.TotalCost.Value > 0)
                .ToDictionaryAsync(f => f.ActivityEnrollmentID!.Value);

            var balanceByChild = new Dictionary<int, decimal>();
            foreach (var registration in canceledRegistrations)
            {
                if (!paidFees.TryGetValue(registration.EnrollmentID, out var fee))
                    continue;

                var alreadyRefunded = await _db.ChildBalances.AnyAsync(b =>
                    b.ActivityID == activityId
                    && b.ChildID == registration.ChildID
                    && b.TransactionType == "Refund");
                if (alreadyRefunded)
                    continue;

                if (!balanceByChild.TryGetValue(registration.ChildID, out var currentBalance))
                {
                    currentBalance = await _db.ChildBalances
                        .Where(b => b.ChildID == registration.ChildID)
                        .OrderByDescending(b => b.BalanceID)
                        .Select(b => b.Balance ?? 0)
                        .FirstOrDefaultAsync();
                }

                var refundAmount = fee.TotalCost!.Value;
                var newBalance = currentBalance + refundAmount;
                _db.ChildBalances.Add(new Core.Models.ChildBalance
                {
                    ChildID = registration.ChildID,
                    ActivityID = activityId,
                    TransactionType = "Refund",
                    Remarks = $"Refund for canceled activity: {registration.Activity.Title}",
                    BalanceChange = refundAmount,
                    Balance = newBalance,
                    CreatedDate = DateTime.UtcNow,
                    CreatedBy = createdBy,
                    UpdatedBy = createdBy,
                    UpdatedDate = DateTime.UtcNow
                });
                balanceByChild[registration.ChildID] = newBalance;
            }

            await _db.SaveChangesAsync();
        }

        private ScheduleTiming CreateTiming(DateTime localTime, string timeZoneId)
        {
            if (!_timeZoneService.IsValidTimeZone(timeZoneId))
                throw new ArgumentException("Please select a valid event time zone.");

            var unspecified = DateTime.SpecifyKind(localTime, DateTimeKind.Unspecified);
            return new ScheduleTiming
            {
                ScheduledAtUtc = _timeZoneService.ConvertLocalToUtc(unspecified, timeZoneId),
                ScheduledLocalTime = unspecified,
                TimeZoneId = timeZoneId
            };
        }

        private void SetTimeZoneOptions(string? selectedTimeZoneId)
        {
            ViewBag.TimeZones = _timeZoneService.GetTimeZones();
            ViewBag.SelectedTimeZoneId = selectedTimeZoneId ?? TimeZoneService.DefaultTimeZoneId;
        }
    }
}
