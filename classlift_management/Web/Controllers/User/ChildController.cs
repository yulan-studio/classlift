
using Core;
using Core.Contexts;
using Core.Email.Notifications;
using Core.Email.Templates;
using Core.FormModels;
using Core.Interfaces;
using Core.Models;
using Core.Repositories;
using Core.Services;
using Core.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Newtonsoft.Json.Linq;
using NuGet.Protocol.Core.Types;
using System.Data.SqlClient;
using System.Diagnostics;
using System.Linq;
using System.Xml.Linq;
using X.PagedList;
using Web.Filters;
using X.PagedList.Extensions;
using static Core.ViewModels.ManageSessionRegistrationsViewModel;



namespace Web.Controllers.User
{


    [Route("Child")]

    //[ApiController]
    public class ChildController : Controller
    {
        private readonly IChildService _childService;
        private readonly AppDbContext _db;
        private readonly ICourseService _courseService;
        private readonly IParentService _parentService;
        private readonly ICityService _cityService;
        private readonly IProvinceService _provinceService;
        private readonly IParentChildService _parentChildService;
        private readonly IEmergencyContactService _emergencyContactService;
        private readonly ICourseEnrollmentService _courseEnrollmentService;
        private readonly ISpecialtyService _specialtyService;
        private readonly IActivityEnrollmentService _activityEnrollmentService;
        private readonly IActivityService _activityService;
        private readonly IFeeService _feeService;
        private readonly IPaymentService _paymentService;
        private readonly IChildBalanceService _balanceService;
        private readonly IChildCalendarService _calendarService;
        private readonly UserManager<Core.Models.User> _userManager;
        private readonly Core.R2.R2StorageService _r2UploadService;
        private readonly ITimeZoneService _timeZoneService;
        private readonly CurrentTenant _currentTenant;
        private readonly IOrganizationEmailNotificationService _emailNotifications;
        private readonly ILogger<ChildController> _logger;
        private readonly IOrganizationPaymentSettingsService _organizationPaymentSettingsService;
        //private readonly AppDbContext _context;


        public ChildController(IChildService childService, IEmergencyContactService emergencyContactService, ICourseService courseService, IChildBalanceService balanceService, IParentService parentService, ICityService cityService, IProvinceService provinceService, IParentChildService parentChildService, ISpecialtyService specialtyService, IActivityService activityService, ICourseEnrollmentService courseEnrollmentService, IActivityEnrollmentService activityEnrollmentService, IFeeService feeService, IPaymentService paymentService, IChildCalendarService calendarService, UserManager<Core.Models.User> userManager, Core.R2.R2StorageService r2UploadService, ITimeZoneService timeZoneService, CurrentTenant currentTenant, IOrganizationEmailNotificationService emailNotifications, IOrganizationPaymentSettingsService organizationPaymentSettingsService, ILogger<ChildController> logger, AppDbContext db)
        {
            _r2UploadService = r2UploadService;
            _childService = childService;
            _balanceService = balanceService;
            _parentService = parentService;
            _cityService = cityService;
            _provinceService = provinceService;
            _parentChildService = parentChildService;
            _courseService = courseService;
            _specialtyService = specialtyService;
            _courseEnrollmentService = courseEnrollmentService;
            _activityService = activityService;
            _activityEnrollmentService = activityEnrollmentService;
            _feeService = feeService;
            _paymentService = paymentService;
            _userManager = userManager;
            _emergencyContactService = emergencyContactService;
            _currentTenant = currentTenant;
            _calendarService = calendarService;
            _timeZoneService = timeZoneService;
            _emailNotifications = emailNotifications;
            _organizationPaymentSettingsService = organizationPaymentSettingsService;
            _logger = logger;
            _db = db;

            //_context = context;   // For transaction
        }

        // ✅ Helper method to get City List
        private async Task<List<SelectListItem>> GetCityList()
        {
            return (await _cityService.GetAllAsync())
                .Select(c => new SelectListItem { Value = c.CityID.ToString(), Text = c.Name })
                .ToList();
        }

        private async Task<List<SelectListItem>> GetProvinceList(int? selectedProvinceId = null)
        {
            return (await _provinceService.GetAllAsync())
                .Select(province => new SelectListItem
                {
                    Value = province.ProvinceID.ToString(),
                    Text = province.Name,
                    Selected = province.ProvinceID == selectedProvinceId
                })
                .ToList();
        }

        private async Task<List<SelectListItem>> GetCityListByProvince(
            int? provinceId,
            int? selectedCityId = null)
        {
            if (!provinceId.HasValue)
                return new List<SelectListItem>();

            return (await _cityService.GetAllAsync())
                .Where(city => city.ProvinceID == provinceId)
                .Select(city => new SelectListItem
                {
                    Value = city.CityID.ToString(),
                    Text = city.Name,
                    Selected = city.CityID == selectedCityId
                })
                .ToList();
        }


        private async Task<List<SelectListItem>> GetCityList(Child child)
        {

            var cities = await _cityService.GetAllAsync();

            return cities.Select(c => new SelectListItem
            {
                Value = c.CityID.ToString(),
                Text = c.Name,
                Selected = c.CityID == child.CityID
            }).ToList();
        }


        [HttpGet("List")]
        // ✅ List all children
        public async Task<IActionResult> List(string sortOrder, int? page, string searchName, string searchCity, string searchGender)
        {
            var children = await _childService.GetAllAsync();
            var childrenWithRequestOrConcerns = await _courseEnrollmentService.GetChildrenWithRequestsOrConcernsAsync();
            var childrenWithDelete = new List<ChildWithDeleteViewModel>();

            if (!string.IsNullOrWhiteSpace(searchName))
            {
                children = children
                    .Where(c => c.Name?.Contains(searchName, StringComparison.OrdinalIgnoreCase) == true)
                    .ToList();
            }

            if (!string.IsNullOrWhiteSpace(searchCity))
            {
                children = children
                    .Where(c => c.City?.Name?.Contains(searchCity, StringComparison.OrdinalIgnoreCase) == true)
                    .ToList();
            }

            if (!string.IsNullOrWhiteSpace(searchGender))
            {
                children = children
                    .Where(c => string.Equals(c.Gender, searchGender, StringComparison.OrdinalIgnoreCase))
                    .ToList();
            }

            {
                ViewData["RequestConcernChildIds"] = childrenWithRequestOrConcerns;
                ViewData["MemberIDParm"] = sortOrder == "id" ? "id_desc" : "id";
                ViewData["NameSortParm"] = sortOrder == "name" ? "name_desc" : "name";
                ViewData["BirthDateSortParm"] = sortOrder == "birthday" ? "birthday_desc" : "birthday";
                ViewData["GenderSortParm"] = sortOrder == "gender" ? "gender_desc" : "gender";
                ViewData["CitySortParm"] = sortOrder == "city" ? "city_desc" : "city";
                ViewData["OAPSortParm"] = sortOrder == "oap" ? "oap_desc" : "oap";
                ViewData["CurrentSort"] = sortOrder;





                children = sortOrder switch
                {
                    "id" => children.OrderBy(c => c.MemberID),
                    "id_desc" => children.OrderByDescending(c => c.MemberID),
                    "name" => children.OrderBy(c => c.Name),
                    "name_desc" => children.OrderByDescending(c => c.Name),
                    "birthday" => children.OrderBy(c => c.BirthDate),
                    "birthday_desc" => children.OrderByDescending(c => c.BirthDate),
                    "gender" => children.OrderBy(c => c.Gender),
                    "gender_desc" => children.OrderByDescending(c => c.Gender),
                    "city" => children.OrderBy(c => c.City.Name),
                    "city_desc" => children.OrderByDescending(c => c.City.Name),
                    "oap" => children.OrderBy(c => c.HasOAP),
                    "oap_desc" => children.OrderByDescending(c => c.HasOAP),
                    _ => children.OrderBy(c => c.Name) // default
                };


                foreach (Child c in children)
                {
                    var canDelete = !await _childService.CheckPaidAsync(c.ChildID) && !await _childService.CheckRegisteredAsync(c.ChildID);
                    var childWithDelete = new ChildWithDeleteViewModel();
                    childWithDelete.Child = c;
                    childWithDelete.CanDelete = canDelete;
                    childrenWithDelete.Add(childWithDelete);
                }

                //return View(childrenWithDelete);

                int pageSize = 40;
                int pageNumber = page ?? 1;


                return View(childrenWithDelete.ToPagedList(pageNumber, pageSize));

            }
                //ViewBag.RequestConcernChildIds = childrenWithConcerns;
                



        }




        //public async Task<IActionResult> List(string searchName)
        ////public IActionResult List(string sortOrder, int? page, string searchName)
        //{

        //    var children = await _childService.GetAllAsync();
        //    if (!string.IsNullOrEmpty(searchName))
        //    {
        //        children = children.Where(c => c.Name.Contains(searchName));
        //    }

        //    //int pageSize = 10;
        //    //int pageNumber = (page ?? 1);

        //    return View(children);
        //}



        // GET: Add View
        [HttpGet("Add")]
        //[HttpGet]
        public async Task<IActionResult> Add()
        {
            ViewBag.ProvinceList = await GetProvinceList();
            ViewBag.CityList = new List<SelectListItem>();

            return View();
        }

        [Authorize(Roles = "Staff")]
        [HttpGet("CitiesByProvince/{provinceId:int}")]
        public async Task<IActionResult> CitiesByProvince(int provinceId)
        {
            var cities = await GetCityListByProvince(provinceId);
            return Json(cities.Select(city => new { city.Value, city.Text }));
        }

        [Authorize(Roles = "Staff")]
        [HttpPost("Add")]
        public async Task<IActionResult> Add(string name, DateTime birthDate, string gender, int? provinceId, int? cityId, string email, string password, bool hasOAP)
        {
            password = "hello123!";
            if (!provinceId.HasValue)
                ModelState.AddModelError(nameof(provinceId), "Please select a province.");
            if (!cityId.HasValue)
                ModelState.AddModelError(nameof(cityId), "Please select a city.");

            if (provinceId.HasValue && cityId.HasValue)
            {
                var selectedCity = (await _cityService.GetAllAsync())
                    .FirstOrDefault(city => city.CityID == cityId.Value);
                if (selectedCity?.ProvinceID != provinceId.Value)
                    ModelState.AddModelError(nameof(cityId), "The selected city does not belong to the selected province.");
            }

            if (!ModelState.IsValid)
            {
                ViewBag.ProvinceList = await GetProvinceList(provinceId);
                ViewBag.CityList = await GetCityListByProvince(provinceId, cityId);
                return View();
            }

            try
            {
                var user = await _userManager.GetUserAsync(User);
                if (user == null)
                    return Challenge();

                var result = await _childService.AddAsync(name, birthDate, gender, cityId!.Value, email, password, hasOAP, user);
                if (!result)
                {
                    ModelState.AddModelError(string.Empty, "Failed in adding the child info.");
                    ViewBag.ProvinceList = await GetProvinceList(provinceId);
                    ViewBag.CityList = await GetCityListByProvince(provinceId, cityId);
                    return View();
                }

                TempData["SuccessMessage"] = "Child info has been added successfully.";
                return RedirectToAction("List"); // Redirect to the child list page


            }
            catch (Exception ex)
            {
                //ModelState.AddModelError(String.Empty, $"{ex.Message}");
                TempData["ErrorMessage"] = ex.Message;
                ViewBag.ProvinceList = await GetProvinceList(provinceId);
                ViewBag.CityList = await GetCityListByProvince(provinceId, cityId);
                return View();

            }

        }

        [Authorize(Roles = "Staff")]
        // ✅ GET: Show Edit form with Child data
        [HttpGet("Edit/{childId}")]
        public async Task<IActionResult> Edit(int childId)
        {
            var child = await _childService.GetAsync(childId);
            if (child == null)
            {
                TempData["ErrorMessage"] = "Child not found.";
                return RedirectToAction("List");
            }

            var selectedProvinceId = child.CityID.HasValue
                ? (await _cityService.GetAsync(child.CityID.Value)).ProvinceID
                : null;
            ViewBag.ProvinceList = await GetProvinceList(selectedProvinceId);
            ViewBag.CityList = await GetCityListByProvince(selectedProvinceId, child.CityID);
            return View(child);
        }


        [Authorize(Roles = "Staff")]
        [HttpPost("Edit/{childId}")]
        [ValidateAntiForgeryToken]

        public async Task<IActionResult> Edit(int childId, string name, DateTime birthDate, string gender, int? provinceId, int? cityId, string email, bool hasOAP/*, string password*/)
        {
            if (!provinceId.HasValue)
                ModelState.AddModelError(nameof(provinceId), "Please select a province.");
            if (!cityId.HasValue)
                ModelState.AddModelError(nameof(cityId), "Please select a city.");

            if (provinceId.HasValue && cityId.HasValue)
            {
                var selectedCity = (await _cityService.GetAllAsync())
                    .FirstOrDefault(city => city.CityID == cityId.Value);
                if (selectedCity?.ProvinceID != provinceId.Value)
                    ModelState.AddModelError(nameof(cityId), "The selected city does not belong to the selected province.");
            }

            if (!ModelState.IsValid)
            {
                var invalidChild = await _childService.GetAsync(childId);
                if (invalidChild == null) return NotFound();

                invalidChild.Name = name;
                invalidChild.BirthDate = birthDate;
                invalidChild.Gender = gender;
                invalidChild.CityID = cityId;
                invalidChild.HasOAP = hasOAP;
                invalidChild.User.Email = email;
                ViewBag.ProvinceList = await GetProvinceList(provinceId);
                ViewBag.CityList = await GetCityListByProvince(provinceId, cityId);
                return View(invalidChild);
            }


            try
            {
                var result = await _childService.UpdateAsync(childId, name, birthDate, gender, cityId!.Value, email, hasOAP/*, string password*/);


                if (!result)
                {
                    ModelState.AddModelError(string.Empty, "Failed to update child information.");
                    var child = await _childService.GetAsync(childId);

                    if (child == null)
                    {
                        return NotFound();
                    }


                    ViewBag.ProvinceList = await GetProvinceList(provinceId);
                    ViewBag.CityList = await GetCityListByProvince(provinceId, cityId);

                    // Pass the coach details to the Edit.cshtml view
                    return View(child);
                }

                TempData["SuccessMessage"] = "Child information updated successfully.";
                return RedirectToAction("List");
            }
            catch (Exception ex)
            {
                ModelState.AddModelError(string.Empty, ex.Message);
                var child = await _childService.GetAsync(childId);

                if (child == null)
                {
                    return NotFound();
                }

                ViewBag.ProvinceList = await GetProvinceList(provinceId);
                ViewBag.CityList = await GetCityListByProvince(provinceId, cityId);

                // Pass the child details to the Edit.cshtml view
                return View(child);
            }
        }

        [Authorize(Roles = "Staff")]
        [HttpGet("ManageNotes/{childId}")]
        public async Task<IActionResult> ManageNotes(int childId)
        {
            var child = await _childService.GetAsync(childId);
            if (child == null) return NotFound();
            return View(child);
        }

        [Authorize(Roles = "Staff")]
        // POST: /Child/Notes/5
        [HttpPost ("ManageNotes/{childId}")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ManageNotes(int childId, [Bind("ChildID,Notes")] Child child)
        {
            
            var existingChild = await _childService.GetAsync(childId);
            if (existingChild == null) return NotFound();

            existingChild.Notes = child.Notes;
             await _childService.UpdateAsync(existingChild);

            TempData["SuccessMessage"] = "Notes saved successfully!";
           
            return RedirectToAction("Participation", new { childId, tab = "ManageNotes" });
        }



        [Authorize(Roles = "Staff")]
        // ✅ GET: Confirm delete page
        [HttpGet("ConfirmDelete/{childId}")]
        public async Task<IActionResult> ConfirmDelete(int childId)
        {
            var child = await _childService.GetAsync(childId);
            if (child == null)
            {
                TempData["ErrorMessage"] = "Child not found.";
                return RedirectToAction("List");
            }

            return View(child);
        }

        [Authorize(Roles = "Staff")]
        // ✅ POST: Delete Child
        [HttpPost("DeleteConfirmed")]
        public async Task<IActionResult> DeleteConfirmed(int childId)
        {
            var success = await _childService.RemoveAsync(childId);
            if (!success)
            {
                TempData["ErrorMessage"] = "Failed to delete child.";
            }
            else
            {
                TempData["SuccessMessage"] = "Child deleted successfully.";
            }

            return RedirectToAction("List");
        }



        [HttpGet("CoreInfo/{childId}")]
        public async Task<IActionResult> CoreInfo(int childId)
        {
            var child = await _childService.GetAsync(childId);
            return View(child);
        }

        [Authorize(Roles = "Staff")]
        [HttpGet("EmergencyContacts/{childId}")]
        public async Task<IActionResult> EmergencyContacts(int childId)
        {
            var child = await _childService.GetAsync(childId);
            return View(child);
        }



        [Authorize(Roles = "Staff")]
        [HttpPost("CoreInfo/{childId}")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CoreInfo(int childId, string? memberID, string? address, string? postCode,
            string? primaryDiagnosis, bool photoConsent, string? email, string? phone,
            string? weChat, string? whatsApp)
        {
            var child = await _childService.GetAsync(childId);
            if (ModelState.IsValid)
            {

                await _childService.UpdateAsync(childId, memberID, address, postCode, primaryDiagnosis,
                    photoConsent, email, phone, weChat, whatsApp);

                return RedirectToAction("MoreInfo", new { childId });
            }
            else
                //return View(child);
                return RedirectToAction("MoreInfo", new { childId });
        }



        [Authorize(Roles = "Staff")]
        [HttpPost("AddEmergencyContact/{childId}")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddEmergencyContact(int childId, string contactName, string relationship, string phone, string email)
        {
            if (ModelState.IsValid)
            {
                EmergencyContact contact = new EmergencyContact
                {
                    ContactName = contactName,
                    Relationship = relationship,
                    Phone = phone,
                    Email = email
                };
                contact.ChildID = childId;

                await _emergencyContactService.AddAsync(contact);

                return RedirectToAction("MoreInfo", new { childId, tab = "EmergencyContacts" });
            }

            return RedirectToAction("MoreInfo", new { childId, tab = "EmergencyContacts" });
        }

        [Authorize(Roles = "Staff")]
        [HttpPost("DeleteEmergencyContact/{contactId}")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteEmergencyContact(int contactId, int childId)
        {
            var contact = await _emergencyContactService.GetAsync(contactId);
            if (contact != null)
            {
                await _emergencyContactService.DeleteAsync(contactId);
            }

            return RedirectToAction("MoreInfo", new { childId, tab = "EmergencyContacts" });
        }





        [Authorize(Roles = "Staff")]
        [HttpGet("Parents/{childId}")]
        public async Task<IActionResult> Parents(int childId, int? editParentId = null)
        {
            var child = await _childService.GetAsync(childId);
            if (child == null)
            {
                TempData["ErrorMessage"] = "Child not found.";
                return RedirectToAction("List");
            }

            var parents = await _parentChildService.GetParentsByChildIdAsync(childId);


            var model = new ManageParentsViewModel
            {
                Child = child,
                Parents = parents
            };

            ViewBag.EditParentId = editParentId; // tells view which row is in edit mode

            return View(model);






        }

        [Authorize(Roles = "Staff")]
        [HttpGet("MoreInfo/{childId}")]
        public async Task<IActionResult> MoreInfo(int childId, string tab = "CoreInfo", int? editParentId = null)
        {
            var child = await _childService.GetAsync(childId);
            //if (child == null)
            //{
            //    TempData["ErrorMessage"] = "Child not found.";
            //    return RedirectToAction("List");
            //}

            ViewBag.ActiveTab = tab;
            ViewBag.EditParentId = editParentId; // pass to view
            return View(child);
        }


        [Authorize(Roles = "Staff")]
        [HttpGet("Participation/{childId}")]
        //public async Task<IActionResult> Participation(int childId, string tab = "ManageRegistrations"/*, int? editParentId = null*/)
        public async Task<IActionResult> Participation(int childId, string tab = "ManageRegistrations"/*, int? editParentId = null*/)
        {
            var child = await _childService.GetAsync(childId);
            //if (child == null)
            //{
            //    TempData["ErrorMessage"] = "Child not found.";
            //    return RedirectToAction("List");
            //}

            ViewBag.ActiveTab = tab;
            //ViewBag.EditParentId = editParentId; // pass to view
            return View(child);
        }




        [Authorize(Roles = "Staff")]
        [HttpPost("AddParent")]
        public async Task<IActionResult> AddParent(int childId, string Name, string Email, string Phone, string Wechat, string WhatsApp, string Relationship)
        {
            try
            {
                // ✅ 1. Create a new Parent object
                var user = await _userManager.GetUserAsync(User);
                if (user == null)
                    return Challenge();

                var newParent = new Parent
                {
                    Name = Name,
                    Phone = Phone,
                    Email = Email,
                    Wechat = Wechat,
                    WhatsApp = WhatsApp,
                    CreatedBy = user.Id, // Assume the user ID of admin/creator
                    CreatedDate = DateTime.UtcNow
                };

                // ✅ 2. Save the parent in the database
                var parentId = await _parentService.AddAndReturnIdAsync(newParent);
                if (parentId == 0)
                {
                    TempData["ErrorMessage"] = "Failed to add parent.";
                    //return RedirectToAction("ManageParents", new { childId });
                }


                var success = await _parentChildService.AddParentToChild(parentId, newParent, childId, Relationship, user.Id); // Assuming CreatedBy = 1
                if (!success)
                {
                    TempData["ErrorMessage"] = "Failed to add parent to child.";
                }
                else
                {
                    TempData["SuccessMessage"] = "Parent added to child successfully.";
                }
            }
            catch (Exception ex)
            {
                TempData["ErrorMessage"] = $"{ex.Message}";
            }


            return RedirectToAction("MoreInfo", new { childId, tab = "Parents" });
        }



        [Authorize(Roles = "Staff")]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateParent(int ParentChildID, int ChildID, string Name, string Email, string Phone, string Wechat, string WhatsApp, string Relationship)
        {


            var parentChild = await _parentChildService.GetParentByParentChildIdAsync(ParentChildID);
            if (parentChild != null)
            {
                var parent = parentChild.Parent;
                parent.Name = Name;
                parent.Email = Email;
                parent.Phone = Phone;
                parent.Wechat = Wechat;
                parent.WhatsApp = WhatsApp;

                await _parentService.UpdateAsync(parent);
                var user = await _userManager.GetUserAsync(User);
                parentChild.Relationship = Relationship;
                parentChild.UpdatedBy = user?.Id ?? parentChild.UpdatedBy;
                parentChild.UpdatedDate = DateTime.UtcNow;
                await _parentChildService.UpdateAsync(parentChild);
                TempData["SuccessMessage"] = "Parent updated successfully.";
            }
            else
            {
                TempData["ErrorMessage"] = "Parent not found.";
            }

            //return RedirectToAction("MoreInfo", new { childId = ChildID });
            return RedirectToAction("MoreInfo", new { ChildID, tab = "Parents" });
        }

        //[Authorize(Roles = "Staff")]
        //[HttpGet("ConfirmDeleteParent/{parentId}")]
        //public async Task<IActionResult> ConfirmDeleteParent(int parentChildId, int childId, int parentId)
        //{
        //    try
        //    {
        //        ViewBag.ChildId = childId;
        //        ViewBag.ParentChildId = parentChildId;

        //        var parent = await _parentService.GetParentByIdAsync(parentId);
        //        return View(parent);
        //    }
        //    catch (Exception ex)
        //    {
        //        TempData["ErrorMessage"] = $"{ex.Message}";
        //        return RedirectToAction("ManageParents", new { childId });
        //    }
        //}


        [Authorize(Roles = "Staff")]
        [HttpPost("DeleteParentConfirmed")]
        public async Task<IActionResult> DeleteParent(int parentChildId, int childId, int parentId)
        {
            try
            {

                var success = await _parentChildService.RemoveParentFromChild(parentChildId);
                success = await _parentService.DeleteAsync(parentId);
                if (!success)
                {
                    TempData["ErrorMessage"] = "Failed to remove parent.";
                }
                else
                {
                    TempData["SuccessMessage"] = "Parent removed successfully.";
                }
                return RedirectToAction("MoreInfo", new { childId, tab = "Parents" });
            }
            catch (Exception ex)
            {
                TempData["ErrorMessage"] = $"{ex.Message}";
                //return RedirectToAction("MoreInfo", new { childId });
                return RedirectToAction("MoreInfo", new { childId, tab = "Parents" });
            }

        }

        
        [Authorize(Roles = "Staff")]
        //[Route("Child/ManageRegistrations/{childId}")]
        [HttpGet("ManageRegistrations/{childId}")]
        public async Task<IActionResult> ManageRegistrations(int childId)
        {
            var enrollmentsWithConcerns = await _courseEnrollmentService.GeEnrollmentsWithScheduleConcernsAsync();
            //ViewBag.RequestConcernChildIds = childrenWithConcerns;
            ViewData["ConcernEnrollmentIds"] = enrollmentsWithConcerns;


            var child = await _childService.GetAsync(childId);
            if (child == null)
            {
                TempData["ErrorMessage"] = "Child not found.";
                return RedirectToAction("List"); // Redirect to child list page if not found
            }

            //Get Registered and Completed Courses
            var courseEnrollments = await _courseEnrollmentService.GetRegisteredEnrollmentsByChildAsync(childId);
            var specialties = await _specialtyService.GetAllAsync();

            ViewBag.SpecialtyList = specialties.Select(s => new SelectListItem
            {
                Value = s.SpecialtyID.ToString(),
                Text = s.Title
            }).ToList();
            var paymentSettings = await _organizationPaymentSettingsService.GetAsync();
            ViewBag.DirectPaymentInstructionTemplate = paymentSettings?.DirectPaymentInstructionTemplate ?? OrganizationPaymentSettingsService.DefaultDirectPaymentInstructionTemplate;

            //var activityRegisteredEnrollments = await _activityEnrollmentService.GetRegisteredEnrollmentsByChildAsync(childId);
            //var activityCanceledEnrollments = await _activityEnrollmentService.GetCanceledEnrollmentsByChildAsync(childId);
            //var activityEnrollments = activityRegisteredEnrollments.Concat(activityCanceledEnrollments);

            var activityEnrollments = await _activityEnrollmentService.GetAllEnrollmentsViewByChildAsync(childId);
            var activities = await _activityService.GetAllActiveOpenAsync();
            var currentBalance = await _balanceService.GetFinalBalanceAsync(childId);

            ViewBag.ActivityList = activities.Select(a => new
            {
                Value = a.ActivityID.ToString(),
                Text = a.Title,
                Sessions = a.Sessions
                    .Where(s => s.Status == "Open" && s.ScheduledAt >= DateTime.UtcNow)
                    .Select(s => new { Id = s.ActivitySessionID, Date = s.ScheduledAt, Hours = s.ScheduledHours, Cost = s.Cost, Capacity = s.MaxCapacity,
                        Registered = s.Enrollments.Count(e => e.Status != "Canceled" && e.Status != "Deleted") })
                    .OrderBy(s => s.Date)
            }).ToList();

            return View("ManageRegistrations", new ManageRegisterationsViewModel
            {
                Child = child,
                CourseEnrollments = courseEnrollments,
                ActivityEnrollments = activityEnrollments,
                CurrentBalance = currentBalance
            });
        }






        [Authorize(Roles = "Child")]
        [HttpGet("MyRegistrations")]
        public async Task<IActionResult> MyRegistrations()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null)
                return Challenge();
            if (user == null)
                return Challenge();

            var child = await _childService.GetByIdAsync(user.Id);
            if (child == null)
                return NotFound();

            //Get Registered and Completed Courses
            var courseEnrollments = await _courseEnrollmentService.GetRegisteredEnrollmentsByChildAsync(child.ChildID);


            //var activityRegisteredEnrollments = await _activityEnrollmentService.GetRegisteredEnrollmentsByChildAsync(child.ChildID);
            //var activityCanceledEnrollments = await _activityEnrollmentService.GetCanceledEnrollmentsByChildAsync(child.ChildID);
            //var activityEnrollments = activityRegisteredEnrollments.Concat(activityCanceledEnrollments);

            var activityEnrollments = await _activityEnrollmentService.GetAllEnrollmentsViewByChildAsync(child.ChildID);


            return View("MyRegistrations", new ManageRegisterationsViewModel
            {
                Child = child,
                CourseEnrollments = courseEnrollments,
                ActivityEnrollments = activityEnrollments
            });
        }




        [HttpGet("GetCoursesBySpecialty")]
        public async Task<IActionResult> GetActiveCoursesBySpecialty(int specialtyId)
        {
            var courses = await _courseService.GetActiveCoursesBySpecialtyAsync(specialtyId);
            var courseOptions = new List<object>();

            foreach (var course in courses)
            {
                var openSessionCount = course.CourseType == "Private" && course.SessionCount.HasValue
                    ? course.SessionCount.Value
                    : (await _courseEnrollmentService
                        .GetOpenSessionsByCourseAsync(course.CourseID))
                        .Count();
                var registeredStudents = (await _courseEnrollmentService.GetRegisteredEnrollmentsByCourseAsync(course.CourseID))
                    .Concat(await _courseEnrollmentService.GetConfirmedEnrollmentsByCourseAsync(course.CourseID))
                    .Where(enrollment => enrollment.ChildID.HasValue && enrollment.EnrollmentID_Ref == null)
                    .Select(enrollment => enrollment.ChildID!.Value)
                    .Distinct()
                    .Count();

                courseOptions.Add(new
                {
                    course.CourseID,
                    course.Title,
                    course.CourseType,
                    course.SessionCount,
                    course.SessionCost,
                    OpenSessionCount = openSessionCount,
                    IsFull = course.CourseType == "Group"
                        && course.MaxCapacity.HasValue
                        && registeredStudents >= course.MaxCapacity.Value
                });
            }

            return Json(courseOptions);
        }

        [Authorize(Roles = "Staff")]
        [HttpPost("RegisterCourse")]
        public async Task<IActionResult> RegisterCourse(int childId, int courseId, decimal scheduledHours, string paymentModel, decimal? totalCost, string? description)
        {

            var user = await _userManager.GetUserAsync(User);
            if (user == null)
                return Challenge();


            //using var transaction = await _context.Database.BeginTransactionAsync();

            try
            {
                var course = await _courseService.GetAsync(courseId);
                var openGroupSessions = course.CourseType == "Group"
                    ? (await _courseEnrollmentService.GetOpenSessionsByCourseAsync(courseId)).ToList()
                    : new List<CourseEnrollment>();
                var shouldCalculateSessionFee = course.CourseType == "Group"
                    || (course.CourseType == "Private" && course.SessionCount.HasValue);
                var requiresTokenPayment = course.CourseType == "Private"
                    && !course.SessionCount.HasValue;

                // Never trust only the hidden UI option. This also rejects a
                // crafted Token request and courses whose setup requires Token.
                if (!_currentTenant.HasFeature(FeatureCodes.CreditTracking)
                    && (string.Equals(paymentModel, "Token", StringComparison.OrdinalIgnoreCase)
                        || requiresTokenPayment))
                {
                    TempData["ErrorMessage"] = "Token payment is not available for your plan.";
                    return RedirectToAction("Participation", new
                    {
                        childId,
                        tab = "ManageRegistrations"
                    });
                }

                if (requiresTokenPayment)
                {
                    paymentModel = "Token";
                    totalCost = null;
                }

                if (shouldCalculateSessionFee)
                {
                    var openSessionCount = course.CourseType == "Private" && course.SessionCount.HasValue
                        ? course.SessionCount.Value
                        : openGroupSessions.Count;

                    totalCost = (course.SessionCost ?? 0) * openSessionCount;
                }

                int newEnrollmentId = await _courseEnrollmentService.AddRegisteredEnrollmentAsync(childId, courseId, scheduledHours, "Registered", user);

                if (totalCost == null)
                {
                    //totalCost = 0;
                    description = "Use Token - Fee will be deducted from your balance per session"; // Ensure description is not null
                }
                else if (totalCost == 0)
                {
                    description = "Free registration — no payment is required.";
                }
                else if (string.Equals(paymentModel, "Direct", StringComparison.OrdinalIgnoreCase))
                {
                    var paymentSettings = await _organizationPaymentSettingsService.GetAsync();
                    description = DirectPaymentInstructionRenderer.Render(
                        paymentSettings?.DirectPaymentInstructionTemplate,
                        totalCost.Value,
                        "this course registration");
                }


                bool success = await _feeService.AddCourseFeeAsync(newEnrollmentId, paymentModel, totalCost, description ?? string.Empty, user);
                if (!success)
                {
                    throw new Exception("Adding course fee failed.");
                }

                foreach (var session in openGroupSessions)
                {
                    success = await _courseEnrollmentService.AddGroupParticipantSessionCopyAsync(
                        childId,
                        courseId,
                        session.ScheduledAt,
                        session.ScheduledHours,
                        session.Location,
                        session.EnrollmentID,
                        "Registered",
                        user);

                    if (!success)
                    {
                        throw new Exception("Adding an open course session failed.");
                    }
                }

                
                //await transaction.CommitAsync();

                TempData["SuccessMessage1"] = $"{_currentTenant.Terminology.ParticipantSingular} registered successfully!";
                await NotifyFamilyOfCourseRegistrationAsync(childId, course);
            }
            catch (Exception ex)
            {
                //await transaction.RollbackAsync();
                TempData["ErrorMessage1"] = $"{ex.Message}";
                //Send email to Yulan
            }

            //return RedirectToAction("ManageRegistrations", new { childId });
            return RedirectToAction("Participation", new { childId, tab = "ManageRegistrations" });


        }

        private async Task NotifyFamilyOfCourseRegistrationAsync(int childId, Course course)
        {
            try
            {
                var child = await _childService.GetAsync(childId);
                var delivery = await _emailNotifications.SendCourseConfirmationRequestedAsync(
                    child.User?.Email,
                    new CourseConfirmationRequestedEmailData(
                        child.Name,
                        course.Title,
                        course.CourseType,
                        "/Child/MyConfirmations",
                        course.Coach?.Name));

                if (!delivery.IsSuccessful)
                {
                    TempData["RegistrationWarningMessage"] =
                        "The participant was registered, but the confirmation email could not be sent.";
                }
            }
            catch (Exception exception)
            {
                _logger.LogError(
                    exception,
                    "Course registration succeeded, but its family confirmation email could not be processed. ChildId={ChildId}, CourseId={CourseId}",
                    childId,
                    course.CourseID);
                TempData["RegistrationWarningMessage"] =
                    "The participant was registered, but the confirmation email could not be sent.";
            }
        }

        [Authorize(Roles = "Staff")]
        [HttpPost("ConfirmPaidCourseRegistration")]
        public async Task<IActionResult> ConfirmPaidCourseRegistration(int enrollmentId, int childId)
        {
            try
            {
                var result = await _courseEnrollmentService
                    .ConfirmPaidCourseRegistrationAsync(enrollmentId, childId);

                if (result == PaidCourseConfirmationResult.Success)
                    TempData["SuccessMessage1"] = "Course registration confirmed successfully.";
                else
                    TempData["ErrorMessage1"] = result switch
                    {
                        PaidCourseConfirmationResult.RegistrationNotFound =>
                            "The course registration could not be found.",
                        PaidCourseConfirmationResult.RegistrationNotPending =>
                            "Only a registered course can be confirmed.",
                        PaidCourseConfirmationResult.FeeNotPaid =>
                            "This course must be paid before Staff can confirm it.",
                        _ => "The course registration could not be confirmed."
                    };
            }
            catch (Exception exception)
            {
                _logger.LogError(
                    exception,
                    "Staff could not confirm paid course registration. EnrollmentId={EnrollmentId}, ChildId={ChildId}",
                    enrollmentId,
                    childId);
                TempData["ErrorMessage1"] = "The course registration could not be confirmed.";
            }

            return RedirectToAction("Participation", new { childId, tab = "ManageRegistrations" });
        }

        [Authorize(Roles = "Staff")]
        [HttpPost("UnregisterCourse")]
        public async Task<IActionResult> UnregisterCourse(int enrollmentId, int childId)
        {
            try
            {
                var success1 = await _feeService.DeleteCourseFeeAsync(enrollmentId);
                var success2 = await _courseEnrollmentService.RemoveRegisteredEnrollmentAsync(enrollmentId);
                

                if (success1&&success2)
                {
                    TempData["SuccessMessage1"] = "Registration removed successfully.";
                }
                else
                {
                    TempData["ErrorMessage1"] = "Failed to remove registration.";
                }
            }
            catch (Exception ex)
            {
                TempData["ErrorMessage1"] = $"{ex.Message}";
            }

            //return RedirectToAction("ManageRegistrations", new { childId });
            return RedirectToAction("Participation", new { childId, tab = "ManageRegistrations" });
        }


        [Authorize(Roles = "Staff")]
        [RequiresFeature(FeatureCodes.ActivityManagement)]
        [HttpPost("RegisterActivity")]
        public async Task<IActionResult> RegisterActivity(int childId, int activityId, int[] sessionIds, string paymentModel, decimal totalCost, string? description)
        {
            try
            {
                var user = await _userManager.GetUserAsync(User);
                if (user == null)
                    return Challenge();

                var success1 = false;
                var success2 = false;

                if (paymentModel is not ("Token" or "Direct"))
                    throw new ArgumentException("Please select a valid payment model.");

                if (sessionIds == null || sessionIds.Length == 0)
                    throw new ArgumentException("Please select at least one available Session.");
                var sessions = await _db.ActivitySessions
                    .Include(s => s.Enrollments)
                    .Where(s => s.ActivityID == activityId && sessionIds.Contains(s.ActivitySessionID) && s.Status == "Open" && s.ScheduledAt >= DateTime.UtcNow)
                    .ToListAsync();
                if (sessions.Count != sessionIds.Distinct().Count())
                    throw new ArgumentException("One or more selected Sessions are no longer available.");
                if (sessions.Any(s => s.Enrollments.Count(e => e.Status != "Canceled" && e.Status != "Deleted") >= s.MaxCapacity))
                    throw new ArgumentException("One or more selected Sessions are full.");
                if (await _db.ActivityEnrollments.AnyAsync(e => e.ChildID == childId && sessionIds.Contains(e.ActivitySessionID!.Value) && (e.Status == "Registered" || e.Status == "Confirmed")))
                    throw new ArgumentException("The participant is already registered for one of the selected Sessions.");

                success1 = true;
                foreach (var session in sessions)
                {
                    var enrollment = new Core.Models.ActivityEnrollment { ChildID = childId, ActivityID = activityId, ActivitySessionID = session.ActivitySessionID, Status = "Registered", CreatedBy = user.Id, CreatedDate = DateTime.UtcNow, UpdatedDate = DateTime.UtcNow };
                    _db.ActivityEnrollments.Add(enrollment);
                    await _db.SaveChangesAsync();
                    var sessionCost = session.Cost;
                    var feeDescription = sessionCost == 0
                        ? "Free registration — no payment is required."
                        : paymentModel == "Token"
                            ? $"Use Token - ${sessionCost:F2} for this session will be deducted from your balance once confirmed."
                            : DirectPaymentInstructionRenderer.Render(
                                (await _organizationPaymentSettingsService.GetAsync())?.DirectPaymentInstructionTemplate,
                                sessionCost,
                                "this activity session");
                    success1 = await _feeService.AddActivityFeeAsync(enrollment.EnrollmentID, paymentModel, sessionCost, feeDescription, user) && success1;
                }
                success2 = true;
                if (!success1 || !success2)
                {
                    TempData["ErrorMessage2"] = "Failed to enroll in activity.";
                }
                else
                {
                    TempData["SuccessMessage2"] = "Successfully enrolled in activity.";
                }
            }
            catch (Exception ex)
            {
                TempData["ErrorMessage2"] = $"{ex.Message}";
            }

            //return RedirectToAction("ManageRegistrations", new { childId });
            return RedirectToAction("Participation", new { childId, tab = "ManageRegistrations" });
        }

        [Authorize(Roles = "Staff")]
        [RequiresFeature(FeatureCodes.ActivityManagement)]
        [HttpPost("UnregisterActivity")]
        public async Task<IActionResult> UnregisterActivity(int enrollmentId, int childId)
        {
            try
            {
                var enrollment = (await _activityEnrollmentService
                    .GetAllEnrollmentsViewByChildAsync(childId))
                    .FirstOrDefault(e => e.EnrollmentID == enrollmentId);

                if (enrollment == null)
                    throw new InvalidOperationException("Activity registration not found.");

                if (enrollment.IsPaid || enrollment.Status == "Confirmed")
                    throw new InvalidOperationException("A paid or confirmed activity registration cannot be removed.");

                if (enrollment.Status is "Canceled" or "Completed")
                    throw new InvalidOperationException("A canceled or completed activity registration cannot be removed.");

                var success1 = await _feeService.DeleteActivityFeeAsync(enrollmentId);
                var success2 = await _activityEnrollmentService.RemoveRegisteredEnrollmentAsync(enrollmentId);

                if (success1 && success2)
                {
                    TempData["SuccessMessage2"] = "Registration removed successfully.";
                }
                else
                {
                    TempData["ErrorMessage2"] = "Failed to remove registration.";
                }

               
            }
            catch (Exception ex)
            {
                TempData["ErrorMessage2"] = $"{ex.Message}";
            }

            //return RedirectToAction("ManageRegistrations", new { childId });
            return RedirectToAction("Participation", new { childId, tab = "ManageRegistrations" });
        }


        [Authorize(Roles = "Staff")]
        [HttpGet("ManagePayments/{childId}")]
        public async Task<IActionResult> ManagePayments(int childId)
        {
            // ✅ Pass ChildID to View
            //ViewBag.ChildID = childId;


            var payments = await _paymentService.GetByChildAsync(childId);
            var child = await _childService.GetAsync(childId);
            var unpaidDirectItems = await _paymentService.GetUnpaidDirectEnrollmentsByChildAsync(childId);

            if (child == null)
            {
                TempData["ErrorMessage"] = "Child not found.";
                return RedirectToAction("List"); // Redirect to child list page if not found
            }
            ManagePaymentsViewModel payment = new ManagePaymentsViewModel
            {
                Payments = payments,
                Child = child
            };

            // Package payments belong to Credit Tracking. Avoid loading or
            // exposing packages when the tenant's plan does not include it.
            var packages = _currentTenant.HasFeature(FeatureCodes.CreditTracking)
                ? await _paymentService.GetAllActivePackagesAsync()
                : Enumerable.Empty<PaymentPackage>();

            // ✅ Populate ViewBag for dropdown
            ViewBag.PaymentPackages = packages.Select(p => new SelectListItem
            {
                Value = p.PackageID.ToString(),
                Text = p.Title
            }).ToList();

            ViewBag.UnpaidDirectItems = unpaidDirectItems;

            return View("ManagePayments", payment);
        }

        [Authorize(Roles = "Staff")]
        [HttpPost("AddPayment")]

        public async Task<IActionResult> AddPayment(int childId, string paymentType, int? packageId, int? feeId, decimal amount, DateTime? paymentDate, IFormFile file)
        {

            var isTokenPayment = string.Equals(paymentType, "package", StringComparison.OrdinalIgnoreCase);
            var isDirectPayment = string.Equals(paymentType, "manual", StringComparison.OrdinalIgnoreCase);
            var isCustomPackage = isTokenPayment && packageId == -1;

            if (!isTokenPayment && !isDirectPayment)
            {
                TempData["ErrorMessage"] = "Please select a payment type.";
                return RedirectToAction("Participation", new { childId, tab = "ManagePayments" });
            }

            if (isTokenPayment && !packageId.HasValue)
            {
                TempData["ErrorMessage"] = "Please select a token payment package.";
                return RedirectToAction("Participation", new { childId, tab = "ManagePayments" });
            }

            if (isDirectPayment && !feeId.HasValue)
            {
                TempData["ErrorMessage"] = "Please select an unpaid course or activity for the direct payment.";
                return RedirectToAction("Participation", new { childId, tab = "ManagePayments" });
            }

            // A payment can have exactly one type. Ignore stale values from the other form section.
            if (isTokenPayment)
                feeId = null;
            else
                packageId = null;

            // Hiding Token Payment in the view is not sufficient protection;
            // reject a crafted package-payment request before uploading files.
            if (isTokenPayment
                && !_currentTenant.HasFeature(FeatureCodes.CreditTracking))
            {
                TempData["ErrorMessage"] = "Token payment is not available for your plan.";
                return RedirectToAction("Participation", new
                {
                    childId,
                    tab = "ManagePayments"
                });
            }

            try
            {
                if (isTokenPayment)
                {
                    if (isCustomPackage)
                    {
                        if (amount <= 0)
                        {
                            TempData["ErrorMessage"] = "Please enter an amount greater than zero for the custom package.";
                            return RedirectToAction("Participation", new { childId, tab = "ManagePayments" });
                        }

                        packageId = null;
                    }
                    else
                    {
                        var selectedPackage = await _db.PaymentPackages
                            .AsNoTracking()
                            .FirstOrDefaultAsync(p => p.PackageID == packageId && p.IsActive);

                        if (selectedPackage is null || selectedPackage.Amount <= 0)
                        {
                            TempData["ErrorMessage"] = "The selected token payment package is not available.";
                            return RedirectToAction("Participation", new { childId, tab = "ManagePayments" });
                        }

                        // Fixed package amounts are authoritative on the server.
                        amount = selectedPackage.Amount;
                    }
                }

                if (feeId.HasValue)
                {
                    var fee = await _feeService.GetAsync(feeId.Value);
                    var belongsToChild = fee?.CourseEnrollment?.ChildID == childId
                        || fee?.ActivityEnrollment?.ChildID == childId;
                    var registrationStatus = fee?.CourseEnrollment?.Status
                        ?? fee?.ActivityEnrollment?.Status;

                    if (!belongsToChild || !string.Equals(registrationStatus, "Confirmed", StringComparison.Ordinal))
                    {
                        TempData["ErrorMessage"] = "Please ask the participant to confirm this registration before adding a payment.";
                        return RedirectToAction("Participation", new { childId, tab = "ManagePayments" });
                    }
                }

                // ✅ Save the receipt file
                //if (file != null && file.Length > 0)
                //{
                //string uploadsFolder = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot/receipts");
                //Directory.CreateDirectory(uploadsFolder);

                //string uniqueFileName = $"{Guid.NewGuid()}_{file.FileName}";
                //string filePath = Path.Combine(uploadsFolder, uniqueFileName);

                //using (var fileStream = new FileStream(filePath, FileMode.Create))
                //{
                //    await receiptFile.CopyToAsync(fileStream);
                //}

                //receiptPath = $"/receipts/{uniqueFileName}";
           // }

                string fileUrl = "";

                if (file != null)
                {
                    // Upload to R2
                    string fileName = String.Concat(childId, "-", DateTimeHelper.GetTorontoTime().ToString("yyyyMMdd-HHmmss"));
                    fileUrl = await _r2UploadService.UploadAsync(file, "payments", fileName);
                }
               

                var user = await _userManager.GetUserAsync(User);
                if (user == null)
                    return Challenge();

                //if(packageId == null)
                //{
                //    packageId = 0; // Default to 0 if no package is selected
                //}

                var result = false;

                if (isTokenPayment)
                { 
                    var paymentId = await _paymentService.AddTokenPaymentAsync(
                        childId,
                        packageId,
                        amount,
                        paymentDate,
                        fileUrl,
                        user,
                        isCustomPackage ? "Custom Package" : null);
                    result = await _balanceService.AddPaymentToBalanceAsync(childId, paymentId, amount, fileUrl, user.Id);
                }

                if (feeId != null)
                {
                    var paymentId = await _paymentService.AddNoneTokenPaymentAsync(childId, feeId, amount, paymentDate, fileUrl, user);

                    if (paymentId > 0)
                        result = true;
                }
                if (result)
                {
                    TempData["SuccessMessage"] = "Payment info has been added successfully.";
                    //return RedirectToAction("ManagePayments");
                    //return RedirectToAction("ManagePayments", new { childId });
                    return RedirectToAction("Participation", new { childId, tab = "ManagePayments" });
                }
                else
                {
                    TempData["ErrorMessage"] = "Payment info was not added.";
                    //return RedirectToAction("ManagePayments", new { childId });
                    return RedirectToAction("Participation", new { childId, tab = "ManagePayments" });
                }
            }
            catch (Exception ex)
            {
                TempData["ErrorMessage"] = $"{ex.Message}";
                //return RedirectToAction("ManagePayments", new { childId });
                return RedirectToAction("Participation", new { childId, tab = "ManagePayments" });
            }
        }

        [Authorize(Roles = "Staff")]
        [HttpPost("RemovePayment")]
        public async Task<IActionResult> RemovePayment(int paymentID, int childId)
        {
            TempData["ErrorMessage"] = "Payments cannot be deleted. Please record a correcting balance adjustment instead.";
            return RedirectToAction("Participation", new { childId, tab = "ManagePayments" });
            /*
            try
            {
                Core.Models.User user = await _userManager.GetUserAsync(User);

                var payment = await _paymentService.GetByIdAsync(paymentID);
                if (payment.PaymentPackageID != null)
                {

                    var result1 = await _balanceService.RemovePaymentToBalanceAsync(childId, paymentID, user.Id);
                    var result2 = await _paymentService.RemoveAsync(paymentID);
                    if (result1 && result2)
                    {
                        TempData["SuccessMessage"] = "Payment info has been deleted.";
                        //return RedirectToAction("ManagePayments", new { childId });
                        return RedirectToAction("Participation", new { childId, tab = "ManagePayments" });
                    }
                    else
                    {
                        TempData["ErrorMessage"] = "Payment info is not deleted.";
                        //return RedirectToAction("ManagePayments", new { childId });
                        return RedirectToAction("Participation", new { childId, tab = "ManagePayments" });
                    }
                }

                else if (payment.FeeID != null)
                {
                    var feeId = payment.FeeID.Value;
                    var result1 = await _feeService.MarkFeeAsUnpaidAsync(feeId);
                    var result2 = await _paymentService.RemoveAsync(paymentID);
                    if (result1 && result2)
                    {
                        TempData["SuccessMessage"] = "Payment info has been deleted.";
                        //return RedirectToAction("ManagePayments", new { childId });
                        return RedirectToAction("Participation", new { childId, tab = "ManagePayments" });
                    }
                    else
                    {
                        TempData["ErrorMessage"] = "Payment info is not deleted.";
                        //return RedirectToAction("ManagePayments", new { childId });
                        return RedirectToAction("Participation", new { childId, tab = "ManagePayments" });
                    }
                }

                else
                {
                    return RedirectToAction("Participation", new { childId, tab = "ManagePayments" });
                }
            }
            catch (Exception ex)
            {
                TempData["ErrorMessage"] = $"{ex.Message}";
                //return RedirectToAction("ManagePayments", new { childId });
                return RedirectToAction("Participation", new { childId, tab = "ManagePayments" });
            }


            }
            */
        }

        [Authorize(Roles = "Staff")]
        [HttpGet("EnrollmentsHistory/{childId}")]

        public async Task<IActionResult> EnrollmentsHistory(int childId)
        {

            var child = await _childService.GetAsync(childId);
            var completedCourses = await _courseEnrollmentService.GetFinishedEnrollmentsByChildAsync(childId);
            var completedActivities = await _activityEnrollmentService.GetFinishedEnrollmentsByChildAsync(childId);

            if (child == null)
                throw new Exception("The child can't be found");

            EnrollmentsHistoryViewModel enrollmentHistory = new EnrollmentsHistoryViewModel
            {
                Child = child,
                CompletedCourses = (List<CourseEnrollment>)completedCourses,
                CompletedActivities = (List<ActivityEnrollment>)completedActivities
            };

            return View("EnrollmentsHistory", enrollmentHistory);
        }

        [Authorize(Roles = "Staff")]
        [HttpGet("PrivateProgress/{childId}/{courseId}/{enrollmentId}")]
        public async Task<IActionResult> PrivateProgress(int childId, int courseId, int enrollmentId)
        {
            var registration = await _courseEnrollmentService.GetAsync(enrollmentId);
            var sessions = await _courseEnrollmentService.GetPrivateProgressSessionsAsync(enrollmentId, childId, courseId);
            if (sessions == null)
            {
                return NotFound();
            }
            ViewBag.CourseTitle = registration.Course.Title;
            return PartialView("_PrivateProgress", sessions);
        }


        [Authorize(Roles = "Child")]
        [HttpGet("MyConfirmations")]
        public async Task<IActionResult> MyConfirmations()
        {
            // Get the currently logged-in user
            var user = await _userManager.GetUserAsync(User);
            if (user == null)
                return Challenge();

            var child = await _childService.GetByIdAsync(user.Id);
            if (child == null)
                return NotFound();

            var scheduledCoursesToConfirm = await _courseEnrollmentService.GetScheduledSessionsToConfirmByChildAsync(child.ChildID);

            var courseSchedulesToConfirmList = new List<CourseSchedulesViewModel>();

            foreach (var group in scheduledCoursesToConfirm.GroupBy(e => e.Course))
            {
                var fee = await _feeService.GetByChildIdCourseIdAsync(child.ChildID, group.Key.CourseID);
                if (fee == null)
                    continue;

                courseSchedulesToConfirmList.Add(new CourseSchedulesViewModel
                {
                    Course = group.Key,
                    CourseID = group.Key.CourseID,
                    Schedules = group.ToList(),
                    Fee = fee
                });
            }

            //private courses
            var privatecourses = await _courseEnrollmentService.GetPrivateEnrollmentsViewByChildAsync(child.ChildID, "Registered");

            var activities = await _activityEnrollmentService.GetEnrollmentsViewByChildAsync(child.ChildID, "Registered");


            var viewModel = new ChildSchedulesToConfirmViewModel
            {
                Child = child,
                ChildID = child.ChildID,
                PrivateCoursesToConfirm = privatecourses.ToList(),  // Private courses to confirm
                CoursesSchedulesToConfirm = courseSchedulesToConfirmList,  // Group course sessions to confirm
                ActivitiesToConfirm = activities.ToList()  // Activities to confirm
            };

            return View("MyConfirmations", viewModel);
        }


        [Authorize(Roles = "Child")]
        [HttpGet("MySchedules")]
        public async Task<IActionResult> MySchedules(int? courseId = null)
        {
            // Get the currently logged-in user
            var user = await _userManager.GetUserAsync(User);
            if (user == null)
                return Challenge();

            var child = await _childService.GetByIdAsync(user.Id);
            if (child == null)
                return NotFound();


            //var scheduledCourses = await _courseEnrollmentService.GetScheduledSessionsByChildAsync(child.ChildID);
            var scheduledCourses = await _courseEnrollmentService.GetUpcomingEnrollmentsByChildAsync(child.ChildID);
            var confirmedCourseRoots = await _courseEnrollmentService.GetConfirmedRootEnrollmentsByChildAsync(child.ChildID);

            var courseSchedulesById = scheduledCourses
                .GroupBy(e => e.CourseID)
                .ToDictionary(group => group.Key, group => new CourseSchedulesViewModel
                {
                    Course = group.First().Course,
                    CourseID = group.Key,
                    Schedules = group.ToList()
                });

            foreach (var root in confirmedCourseRoots)
            {
                if (!courseSchedulesById.ContainsKey(root.CourseID))
                {
                    courseSchedulesById[root.CourseID] = new CourseSchedulesViewModel
                    {
                        Course = root.Course,
                        CourseID = root.CourseID
                    };
                }
            }

            var courseSchedulesList = courseSchedulesById.Values
                .OrderBy(course => course.Course.Title)
                .ToList();

            foreach (var courseSchedule in courseSchedulesList)
            {
                var root = confirmedCourseRoots.FirstOrDefault(root => root.CourseID == courseSchedule.CourseID);
                courseSchedule.RootEnrollment = root;

                if (root?.Course.CourseType == "Private" && root.Course.SessionCount.HasValue)
                {
                    var countedSessions = await _courseEnrollmentService
                        .GetCountedSessionCountByRootEnrollmentAsync(root.EnrollmentID);
                    courseSchedule.RemainingPrivateSessions = Math.Max(
                        0,
                        root.Course.SessionCount.Value - countedSessions);
                }
            }


            var activityEnrollments = await _activityEnrollmentService.GetUpcomingEnrollmentsByChildAsync(child.ChildID);

            var notificationStatuses = new[] { "Canceled", "Deleted", "RequestToReschedule", "RequestToLeave", "OnLeave" };
            var notificationCount = await _db.CourseEnrollments
                .AsNoTracking()
                .CountAsync(e => e.ChildID == child.ChildID
                    && e.ScheduledAt.HasValue
                    && e.ScheduledAt.Value >= DateTime.UtcNow
                    && notificationStatuses.Contains(e.Status));
            notificationCount += await _db.CourseEnrollments
                .AsNoTracking()
                .CountAsync(e => e.ChildID == child.ChildID
                    && e.Status == "Registered"
                    && e.EnrollmentID_Ref == null);
            notificationCount += await _db.ActivityEnrollments
                .AsNoTracking()
                .CountAsync(e => e.ChildID == child.ChildID && e.Status == "Registered");
            notificationCount += await _db.ActivityEnrollments
                .AsNoTracking()
                .CountAsync(e => e.ChildID == child.ChildID
                    && e.ActivitySessionID.HasValue
                    && e.ActivitySession != null
                    && e.ActivitySession.ScheduledAt >= DateTime.UtcNow
                    && e.Status == "Canceled");


            var viewModel = new ChildSchedulesViewModel
            {
                Child = child,
                ChildID = child.ChildID,
                CoursesSchedules = courseSchedulesList,
                ActivitySchedules = activityEnrollments
            };

            ViewBag.NotificationCount = notificationCount;

            return View("MySchedules", viewModel);
        }

        [Authorize(Roles = "Child")]
        [RequiresFeature(FeatureCodes.StudentScheduleRequest)]
        [HttpPost("SaveSchedulePreference")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveSchedulePreference(
            SchedulePreferenceViewModel model,
            CancellationToken cancellationToken)
        {
            var user = await _userManager.GetUserAsync(User);
            var child = user == null ? null : await _childService.GetByIdAsync(user.Id);
            if (child == null)
                return NotFound();

            if (!ModelState.IsValid)
            {
                TempData["SchedulePreferenceError"] = ModelState.Values
                    .SelectMany(value => value.Errors)
                    .Select(error => error.ErrorMessage)
                    .FirstOrDefault(message => !string.IsNullOrWhiteSpace(message))
                    ?? "Please review your scheduling preference.";
                return RedirectToAction(nameof(MySchedules));
            }

            var preference = string.IsNullOrWhiteSpace(model.SchedulePreference)
                ? null
                : model.SchedulePreference.Trim();
            var updated = await _courseEnrollmentService.UpdateSchedulePreferenceAsync(
                child.ChildID,
                model.CourseID,
                preference,
                cancellationToken);
            if (!updated)
                return BadRequest("This course could not accept a scheduling preference.");

            TempData["SchedulePreferenceSuccess"] = "Your scheduling preference has been saved.";
            return RedirectToAction(nameof(MySchedules));
        }

        [Authorize(Roles = "Child")]
        [HttpGet("Notifications")]
        public async Task<IActionResult> Notifications()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null)
                return Challenge();

            var child = await _childService.GetByIdAsync(user.Id);
            if (child == null)
                return NotFound();

            var now = DateTime.UtcNow;
            var statuses = new[] { "Canceled", "Deleted", "RequestToReschedule", "RequestToLeave", "OnLeave" };
            var items = await _db.CourseEnrollments
                .AsNoTracking()
                .Include(e => e.Course)
                .Where(e => e.ChildID == child.ChildID
                    && e.ScheduledAt.HasValue
                    && e.ScheduledAt.Value >= now
                    && statuses.Contains(e.Status))
                .OrderBy(e => e.ScheduledAt)
                .ThenBy(e => e.Course.Title)
                .Select(e => new ChildNotificationItem
                {
                    CourseId = e.CourseID,
                    CourseTitle = e.Course.Title,
                    ScheduledAt = e.ScheduledAt!.Value,
                    Status = e.Status
                })
                .ToListAsync();

            var pendingCourseConfirmations = await _db.CourseEnrollments
                .AsNoTracking()
                .Include(e => e.Course)
                .Where(e => e.ChildID == child.ChildID
                    && e.Status == "Registered"
                    && e.EnrollmentID_Ref == null)
                .Select(e => new ChildConfirmationNotificationItem
                {
                    EnrollmentId = e.EnrollmentID,
                    Type = "Course",
                    Title = e.Course.Title
                })
                .ToListAsync();

            var pendingActivityConfirmations = await _db.ActivityEnrollments
                .AsNoTracking()
                .Include(e => e.Activity)
                .Where(e => e.ChildID == child.ChildID && e.Status == "Registered")
                .Select(e => new ChildConfirmationNotificationItem
                {
                    EnrollmentId = e.EnrollmentID,
                    Type = "Activity",
                    Title = e.Activity.Title
                })
                .ToListAsync();

            var activityItems = await _db.ActivityEnrollments
                .AsNoTracking()
                .Include(e => e.Activity)
                .Include(e => e.ActivitySession)
                .Where(e => e.ChildID == child.ChildID
                    && e.ActivitySessionID.HasValue
                    && e.ActivitySession != null
                    && e.ActivitySession.ScheduledAt >= now
                    && e.Status == "Canceled")
                .OrderBy(e => e.ActivitySession.ScheduledAt)
                .ThenBy(e => e.Activity.Title)
                .Select(e => new ChildActivityNotificationItem
                {
                    ActivityId = e.ActivityID,
                    ActivityTitle = e.Activity.Title,
                    ScheduledAt = e.ActivitySession!.ScheduledAt,
                    Status = e.Status
                })
                .ToListAsync();

            return View(new ChildNotificationsViewModel
            {
                Items = items,
                ActivityItems = activityItems,
                PendingConfirmations = pendingCourseConfirmations
                    .Concat(pendingActivityConfirmations)
                    .OrderBy(item => item.Type)
                    .ThenBy(item => item.Title)
                    .ToList()
            });
        }





        [Authorize(Roles = "Child")]
        [HttpGet("MyCompletedEnrollments")]
        [HttpGet("MyProgress")]
        public async Task<IActionResult> MyCompletedEnrollments(string sortOrder)
        {
            ViewData["CurrentSort"] = sortOrder;

            ViewData["CourseSortParm"] = String.IsNullOrEmpty(sortOrder) ? "course_desc" : "course";
            ViewData["ScheduledAtSortParm"] = sortOrder == "scheduledAt" ? "scheduledAt_desc" : "scheduledAt";


            var user = await _userManager.GetUserAsync(User);
            if (user == null)
                return Challenge();

            var child = await _childService.GetByIdAsync(user.Id);
            if (child == null)
                return NotFound();


            var completedCourses = await _courseEnrollmentService.GetFinishedEnrollmentsByChildAsync(child.ChildID);
            var completedActivities = await _activityEnrollmentService.GetFinishedEnrollmentsByChildAsync(child.ChildID);

            var courseSchedulesList = completedCourses
                .GroupBy(e => e.Course)
                .Select(group => new CourseSchedulesViewModel
                {
                    Course = group.Key,
                    CourseID = group.Key.CourseID,
                    Schedules = group.OrderBy(e => e.ScheduledAt).ToList()
                }).ToList();

            switch (sortOrder)
            {
                case "course":
                    completedCourses = completedCourses.OrderBy(e => e.Course.Title);
                    break;

                case "course_desc":
                    completedCourses = completedCourses.OrderByDescending(e => e.Course.Title);
                    break;

                case "scheduledAt":
                    completedCourses = completedCourses.OrderBy(e => e.ScheduledAt);
                    break;

                case "scheduledAt_desc":
                    completedCourses = completedCourses.OrderByDescending(e => e.ScheduledAt);
                    break;

                default:
                    completedCourses = completedCourses.OrderBy(e => e.Course.Title);
                    break;
            }


            var scheduleHistory = new ChildSchedulesViewModel
            {
                Child = child,
                ChildID = child.ChildID,
                CoursesSchedules = courseSchedulesList,
                ActivitySchedules = completedActivities
            };

            return View("MyCompletedEnrollments", scheduleHistory);
        }

        [Authorize(Roles = "Child")]
        [HttpPost("SaveCompletedCourseFeedback")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveCompletedCourseFeedback(int enrollmentId, string? feedback)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null)
                return Challenge();

            var child = await _childService.GetByIdAsync(user.Id);
            var session = await _courseEnrollmentService.GetAsync(enrollmentId);

            if (child == null || session == null || session.ChildID != child.ChildID)
                return BadRequest("The session does not belong to this participant.");

            if (session.Status is not ("Completed" or "Canceled" or "OnLeave"))
                return BadRequest("Feedback can only be saved for a finished session.");

            session.ParentNote = feedback?.Trim();
            await _courseEnrollmentService.UpdateSessionAsync(session);

            return RedirectToAction(nameof(MyCompletedEnrollments));
        }



        [Authorize(Roles = "Child")]
        [RequiresFeature(FeatureCodes.CreditTracking)]
        [HttpGet("MyBalance")]
        public async Task<IActionResult> MyBalance()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null)
                return Challenge();

            var child = await _childService.GetByIdAsync(user.Id);
            if (child == null)
                return NotFound();

            var balances = await _balanceService.GetBalanceHistoryAsync(child.ChildID);
            var finalBalance = await _balanceService.GetFinalBalanceAsync(child.ChildID);
            ViewBag.FinalBalance = finalBalance;
            return View(balances);
        }


        [Authorize(Roles = "Child")]
        [HttpGet("MyPayments")]
        public async Task<IActionResult> MyPayments()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null)
                return Challenge();

            var child = await _childService.GetByIdAsync(user.Id);
            if (child == null)
                return NotFound();
            //var balances = await _balanceService.GetBalanceHistoryAsync(child.ChildID);
            //var finalBalance = await _balanceService.GetFinalBalanceAsync(child.ChildID);

            var payments = await _paymentService.GetByChildAsync(child.ChildID);
            var paymentViewModel = new ManagePaymentsViewModel
            {
                Payments = payments,
                Child = child
            };
            
            return View(paymentViewModel);
        }





        [Authorize(Roles = "Staff")]
        [RequiresFeature(FeatureCodes.CreditTracking)]
        [HttpGet("ManageBalance/{childId}")]
        public async Task<IActionResult> ManageBalance(int childId)
        {
            var balances = await _balanceService.GetBalanceHistoryAsync(childId);
            var finalBalance = await _balanceService.GetFinalBalanceAsync(childId);
            //ViewBag.FinalBalance = finalBalance;
            //return View(balances);
            var model = new ManageChildBalanceViewModel
            {
                ChildID = childId,
                CurrentBalance = finalBalance,
                BalanceHistory = balances
            };

            return View(model);

        }





        [Authorize(Roles = "Staff")]
        [RequiresFeature(FeatureCodes.CreditTracking)]
        [HttpPost("FixBalance")]
        public async Task<IActionResult> FixBalance(int childId, string actionType, decimal amount, string remarks)
        {

            //string calculationPath = null;

            // ✅ Save the receipt file
            //if (calculationFile != null && calculationFile.Length > 0)
            //{
            //    string uploadsFolder = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot/calculations");
            //    Directory.CreateDirectory(uploadsFolder);

            //    string uniqueFileName = $"{Guid.NewGuid()}_{calculationFile.FileName}";
            //    string filePath = Path.Combine(uploadsFolder, uniqueFileName);

            //    using (var fileStream = new FileStream(filePath, FileMode.Create))
            //    {
            //        await calculationFile.CopyToAsync(fileStream);
            //    }

            //    calculationPath = $"/calculations/{uniqueFileName}";
            //}

            var user = await _userManager.GetUserAsync(User);
            if (user == null)
                return Challenge();

            //var userId = int.Parse(User.FindFirst("UserId").Value); // assuming you store UserId in claims

            var result = await _balanceService.AddBalanceFixAsync(
                childId,
                actionType,
                amount,
                remarks,
                null,
                user.Id
            );

            TempData["SuccessMessage"] = $"{actionType} of {amount:C} completed successfully.";

           // return RedirectToAction(nameof(ManageBalance), new { childId = model.ChildID });
            return RedirectToAction("Participation", new { childId, tab = "ManageBalance" });
        }




        //Add course sessions to a child who has registered to a group course 
        [Authorize(Roles = "Staff")]
        [HttpGet("ManageSessionRegistrations")]
        public async Task<IActionResult> ManageSessionRegistrations(int childId, int courseId)
        {

            ViewBag.ChildID = childId;
            ViewBag.CourseID = courseId;

            // Sessions the child already registered to
            var allEnrolledSessions = await _courseEnrollmentService.GetEnrollmentsByCourseChildAsync(courseId, childId);


            //var allSessions = await _courseEnrollmentService.GetEnrollmentsByCourseChildAsync(courseId, childId);

            var all_sessions = allEnrolledSessions.Select(e => new SessionViewModel
            {
                EnrollmentID = e.EnrollmentID,
                ScheduledAt = e.ScheduledAt ?? DateTime.MinValue,
                ScheduledHours = e.ScheduledHours ?? 0,
                Status = e.Status,
                ParentNote = e.ParentNote,
                StaffNote = e.StaffNote
            }).ToList();

            //var scheduledSessions = await _courseEnrollmentService.GetSchedulesByCourseChildAsync(courseId, childId);

            //var scheduled_sessions = scheduledSessions.Select(e => new SessionViewModel
            //{
            //    EnrollmentID = e.EnrollmentID,
            //    ScheduledAt = e.ScheduledAt ?? DateTime.MinValue,
            //    ScheduledHours = e.ScheduledHours ?? 0,
            //    Status = e.Status,
            //    ParentNote = e.ParentNote,
            //    StaffNote = e.StaffNote
            //}).ToList();

            Child child = await _childService.GetAsync(childId);
            Course course = await _courseService.GetAsync(courseId);

            var viewModel = new ManageSessionRegistrationsViewModel
            {
                Child = child,
                Course = course,
                ChildID = childId,
                CourseID = courseId,
                AllSessions = all_sessions

            };

            return View(viewModel);
        }

        [Authorize(Roles = "Staff")]
        [HttpPost("UpdateAllSessions")]
        public async Task<IActionResult> UpdateAllSessions(UpdateAllSessionsFormModel formModel)
        {
            if (formModel.AllSessions == null || !formModel.AllSessions.Any())
            {
                TempData["ErrorMessage"] = "No sessions submitted.";
                return RedirectToAction("ManageSessionRegistrations", new { courseId = formModel.CourseID, childId = formModel.ChildID });
            }

            try
            {
                foreach (var session in formModel.AllSessions)
                {
                    if (string.IsNullOrWhiteSpace(session.Status))
                        throw new ArgumentException("A session status is required.");

                    var existingSession = await _courseEnrollmentService.GetAsync(session.EnrollmentID);
                    if (existingSession.CourseID != formModel.CourseID
                        || existingSession.ChildID != formModel.ChildID
                        || existingSession.EnrollmentID_Ref == null)
                    {
                        throw new ArgumentException("A submitted session does not belong to this registration.");
                    }

                    existingSession.Status = session.Status;
                    existingSession.StaffNote = session.StaffNote;
                    var updated = await _courseEnrollmentService.UpdateSessionAsync(existingSession);
                    if (!updated)
                        throw new InvalidOperationException("A session could not be updated.");
                }

                TempData["SuccessMessage"] = "Session updates saved successfully.";
            }
            catch (Exception ex)
            {
                TempData["ErrorMessage"] = $"Session updates could not be saved: {ex.Message}";
            }

            return RedirectToAction("ManageSessionRegistrations", new { childId = formModel.ChildID, courseId = formModel.CourseID });

            //try
            //{
            //    foreach (var session in model.AllSessions)
            //    {
            //        var enrollment = await _courseEnrollmentService.GetAsync(session.EnrollmentID);

            //        if (enrollment != null)
            //        {
            //            enrollment.Status = session.Status;
            //            enrollment.StaffNote = session.StaffNote;
            //            enrollment.UpdatedDate = DateTime.UtcNow;
            //            var result = await _courseEnrollmentService.UpdateSessionAsync(enrollment);
            //        }
            //    }
            //}
            //catch (Exception ex)
            //{
            //    TempData["ErrorMessage"] = $"{ex.Message}";
            //    return RedirectToAction("ManageSessionRegistrations", new { childId = model.ChildID, courseId = model.CourseID });
            //}

            //return RedirectToAction("ManageSessionRegistrations", new { childId = model.ChildID, courseId = model.CourseID });
        }



        [Authorize(Roles = "Child")]
        [HttpPost("UpdateSchedules")]
        public async Task<IActionResult> UpdateSchedules(UpdateSchedulesFormModel model)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null)
                return Challenge();

            var child = await _childService.GetByIdAsync(user.Id);

            if (child == null)
                return NotFound("Child not found.");


            //model?.S.Course.CourseType



            if (model?.Schedules != null && model.Schedules.Any())
            {
                try
                {
                    var course = await _courseService.GetAsync(model.CourseID);
                    var submittedRequests = new List<CourseEnrollment>();

                    foreach (var schedule in model.Schedules)
                    {
                        var existing = await _courseEnrollmentService.GetAsync(schedule.EnrollmentID);
                        if (existing.ChildID != child.ChildID || existing.CourseID != model.CourseID)
                            return BadRequest("The session does not belong to the selected participant and course.");

                        var previousStatus = existing.Status;
                        var previousNote = existing.ParentNote;
                        if (existing != null)
                        {
                            if (existing.Status != "Canceled" && existing.Status != "Deleted" && schedule.Status != null)  //schedule.Status is not null means Status dropdown list is enabled
                            {
                                if (course.CourseType == "Private"
                                    && course.PrivateSchedulingMode == "Staff"
                                    && !string.Equals(schedule.Status, existing.Status, StringComparison.Ordinal))
                                {
                                    return BadRequest("The status of a Staff-managed private-course session cannot be changed by the participant.");
                                }

                                var allowedStatuses = course.CourseType == "Private"
                                    ? course.PrivateSchedulingMode == "Staff"
                                        ? new[] { existing.Status }
                                        : new[] { "Scheduled", "RequestToReschedule" }
                                    : new[] { "Scheduled", "RequestToLeave" };
                                if (!allowedStatuses.Contains(schedule.Status))
                                    return BadRequest("The selected schedule request is not available for this course.");

                                existing.Status = schedule.Status;
                                existing.ParentNote = schedule.ParentNote;
                            }

                            else if (existing.Status != "Canceled" && existing.Status != "Deleted" && schedule.Status == null)  //schedule.Status is null means Status dropdown list is disabled
                            {
                                //existing.Status = schedule.Status;
                                existing.ParentNote = schedule.ParentNote;
                            }

                            var updated = await _courseEnrollmentService.UpdateSessionAsync(existing);
                            if (!updated)
                                throw new InvalidOperationException("One or more schedule changes could not be saved.");

                            var isRequest = existing.Status is "RequestToReschedule" or "RequestToLeave";
                            var requestChanged = !string.Equals(
                                    previousStatus,
                                    existing.Status,
                                    StringComparison.Ordinal)
                                || !string.Equals(
                                    previousNote?.Trim(),
                                    existing.ParentNote?.Trim(),
                                    StringComparison.Ordinal);
                            if (isRequest && requestChanged)
                                submittedRequests.Add(existing);
                        }
                    }



                    if (submittedRequests.Count > 0)
                    {
                        await NotifyScheduleChangeRequestAsync(child, course, submittedRequests);
                    }

                    if (TempData["WarningMessage1"] == null)
                    {
                        TempData["SuccessMessage1"] = "Schedules updated successfully.";
                        TempData["CourseID"] = model.CourseID;
                    }
                }

                catch (Exception ex)
                {
                    TempData["ErrorMessage1"] = ex.Message;   //This seems to be strange
                    TempData["CourseID"] = model.CourseID;
                }

            }


            return RedirectToAction("MySchedules");
        }

        private async Task NotifyScheduleChangeRequestAsync(
            Child child,
            Course course,
            IReadOnlyList<CourseEnrollment> requests)
        {
            try
            {
                var requestTypes = string.Join(", ", requests
                    .Select(request => RequestDisplayName(request.Status))
                    .Distinct(StringComparer.OrdinalIgnoreCase));
                var requestDetails = string.Join("; ", requests.Select(request =>
                {
                    var schedule = request.ScheduledAt.HasValue
                        ? _timeZoneService.ConvertUtcToLocal(
                            DateTime.SpecifyKind(request.ScheduledAt.Value, DateTimeKind.Utc),
                            request.ScheduledTimeZoneId ?? userTimeZone(child.User))
                            .ToString("MMMM d, yyyy 'at' h:mm tt")
                        : "Unscheduled session";
                    var note = string.IsNullOrWhiteSpace(request.ParentNote)
                        ? string.Empty
                        : $" — {request.ParentNote.Trim()}";
                    return $"{schedule}: {RequestDisplayName(request.Status)}{note}";
                }));

                var rootEnrollmentId = requests
                    .Select(request => request.EnrollmentID_Ref)
                    .FirstOrDefault(reference => reference.HasValue);
                var actionPath = string.Equals(course.CourseType, "Private", StringComparison.OrdinalIgnoreCase)
                    ? $"/Coach/ManageSchedules/{child.ChildID}?courseId={course.CourseID}&enrollmentId={rootEnrollmentId}"
                    : $"/Child/ManageSessionRegistrations?childId={child.ChildID}&courseId={course.CourseID}";
                var data = new ScheduleChangeRequestedEmailData(
                    child.Name,
                    course.Title,
                    $"{child.Name}'s family ({requestTypes})",
                    actionPath,
                    requestDetails);

                OrganizationNotificationResult delivery;
                if (string.Equals(course.CourseType, "Private", StringComparison.OrdinalIgnoreCase))
                {
                    delivery = await _emailNotifications.SendScheduleChangeRequestedToCoachAsync(
                        course.Coach?.User?.Email,
                        data);
                }
                else
                {
                    delivery = await _emailNotifications.SendScheduleChangeRequestedToOrganizationAsync(data);
                }

                if (!delivery.IsSuccessful)
                {
                    TempData["WarningMessage1"] =
                        "Your schedule request was saved, but the notification email could not be sent.";
                    TempData["CourseID"] = course.CourseID;
                }
            }
            catch (Exception exception)
            {
                _logger.LogError(
                    exception,
                    "Schedule request was saved, but its notification email could not be processed. ChildId={ChildId}, CourseId={CourseId}",
                    child.ChildID,
                    course.CourseID);
                TempData["WarningMessage1"] =
                    "Your schedule request was saved, but the notification email could not be sent.";
                TempData["CourseID"] = course.CourseID;
            }

            static string userTimeZone(Core.Models.User user) =>
                string.IsNullOrWhiteSpace(user.TimeZoneId)
                    ? TimeZoneService.DefaultTimeZoneId
                    : user.TimeZoneId;
        }

        private static string RequestDisplayName(string status) => status switch
        {
            "RequestToReschedule" => "Request to Reschedule",
            "RequestToLeave" => "Request to Leave",
            _ => status
        };





        [Authorize(Roles = "Child")]
        [HttpPost("UpdateSchedulesToConform")]

        public async Task<IActionResult> UpdateSchedulesToConform(UpdateSchedulesToConfirmFormModel model, string actionType)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null)
                return Challenge();

            var child = await _childService.GetByIdAsync(user.Id);

            if (child == null)
                return NotFound("Child not found.");

            

            if (actionType == "Delete")
            {
                if (!_currentTenant.HasFeature(FeatureCodes.SelfServiceRegistrationCancellation))
                {
                    TempData["ErrorMessage2"] = "Self-service registration cancellation is not enabled for this organization.";
                    return RedirectToAction("MyConfirmations");
                }

                await RemovePendingCourseRegistrationAsync(child.ChildID, model.CourseID);
                return RedirectToAction("MyConfirmations");
            }

            if (actionType == "Confirm")
            {
                var fee = await _feeService.GetByChildIdCourseIdAsync(child.ChildID, model.CourseID);
                if (fee == null || !fee.CourseEnrollmentID.HasValue)
                {
                    TempData["ErrorMessage2"] = "The course fee could not be found.";
                    return RedirectToAction("MyConfirmations");
                }

                bool result1 = true;
                if (fee.PaymentModel == "Token" && !fee.IsPaid)
                {
                    if (!fee.TotalCost.HasValue)
                    {
                        TempData["ErrorMessage2"] = "The token fee amount could not be found.";
                        return RedirectToAction("MyConfirmations");
                    }

                    result1 = await _balanceService.DeductGroupCourseCostAsync(child.ChildID, model.CourseID, fee.TotalCost.Value, user.Id);
                }

                if (!result1)
                {
                    TempData["ErrorMessage2"] = "The token balance could not be deducted. The course was not confirmed.";
                    return RedirectToAction("MyConfirmations");
                }

                //public async Task<IEnumerable<CourseEnrollment>> GetEnrollmentsByCourseChildAsync(int courseId, int childId)
                int? enrollmentId = await _courseEnrollmentService.GetEnrollmentIdByChildAndCourseAsync(model.CourseID, child.ChildID, "Registered");
                if (enrollmentId == null)
                    enrollmentId = await _courseEnrollmentService.GetEnrollmentIdByChildAndCourseAsync(model.CourseID, child.ChildID, "Confirmed");

                bool result2 = false;
                if (enrollmentId!=null)
                {
                    result2 = await _courseEnrollmentService.UpdateCourseEnrollmentStatusToConfirmedAsync(enrollmentId.Value);
                }
                
                bool result3 = true;


                if (fee.PaymentModel == "Token" && !fee.IsPaid)
                {
                    result3 = await _feeService.UpdateCourseIsPaidAsync(fee.CourseEnrollmentID.Value, user.Id);
                }

                bool result4 = true;
                if (result1 == true && result2 == true && result3 == true)
                {
                    if (model.Schedules != null && model.Schedules.Any())
                    {
                        foreach (var schedule in model.Schedules)
                        {
                            var existing = await _courseEnrollmentService.GetAsync(schedule.EnrollmentID);
                            if (existing != null)
                            {
                                if (existing.Status == "Registered")
                                {
                                    existing.Status = "Scheduled";
                                }

                                result4 = await _courseEnrollmentService.UpdateSessionAsync(existing) && result4;
                            }
                        }
                    }

                    if (result4)
                    {
                        var notificationsSent = await NotifyGroupCourseConfirmedAsync(child!, model.CourseID);
                        TempData["SuccessMessage2"] = notificationsSent
                            ? "The course schedules have been confirmed successfully. Please check your <a href=\"/Child/MySchedules\">Schedules</a>."
                            : "The course schedules were confirmed successfully. Please check your <a href=\"/Child/MySchedules\">Schedules</a>. However, the organization notification email could not be sent.";
                    }
                }
            }


            return RedirectToAction("MyConfirmations");
        }




        [Authorize(Roles = "Child")]
        [HttpPost("UpdateCourseToConform")]

        public async Task<IActionResult> UpdateCourseToConform(PrivateCourseEnrollmentViewModel model, string actionType)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null)
                return Challenge();

            var child = await _childService.GetByIdAsync(user.Id);

            if (child == null)
                return NotFound("Child not found.");


            if (actionType == "Delete")
            {
                if (!_currentTenant.HasFeature(FeatureCodes.SelfServiceRegistrationCancellation))
                {
                    TempData["ErrorMessage2"] = "Self-service registration cancellation is not enabled for this organization.";
                    return RedirectToAction("MyConfirmations");
                }

                await RemovePendingCourseRegistrationAsync(child.ChildID, model.CourseID);
                return RedirectToAction("MyConfirmations");
            }

            if (actionType == "Confirm")
            {
                var fee = await _feeService.GetFeeForCourseEnrollmentAsync(model.EnrollmentID);
                if (fee?.CourseEnrollment == null || fee.CourseEnrollment.ChildID != child.ChildID)
                {
                    TempData["ErrorMessage2"] = "The course fee could not be found.";
                    return RedirectToAction("MyConfirmations");
                }

                var courseId = fee.CourseEnrollment.CourseID;

                bool result1 = true;

                if (fee.PaymentModel == "Token" && !fee.IsPaid && fee.TotalCost.HasValue)
                {
                    result1 = await _balanceService.DeductCourseCostAsync(child.ChildID, courseId, fee.TotalCost.Value, user.Id);
                }

                if (!result1)
                {
                    TempData["ErrorMessage2"] = "The token balance could not be deducted. The course was not confirmed.";
                    return RedirectToAction("MyConfirmations");
                }

                bool result2 = await _courseEnrollmentService.UpdateCourseEnrollmentStatusToConfirmedAsync(model.EnrollmentID);

                bool result3 = true;


                if (fee.PaymentModel == "Token" && !fee.IsPaid && fee.TotalCost.HasValue)
                {
                    result3 = await _feeService.UpdateCourseIsPaidAsync(model.EnrollmentID, user.Id);
                }

                if (result1 && result2 && result3)
                {
                    // TempData["SuccessMessage3"] = "Activity schedules confirmed successfully. Please check the schedules in " + <a href=\"/Child/MySchedules\">Schedules</a>;
                    var notificationsSent = await NotifyPrivateCourseConfirmedAsync(child, courseId, model.EnrollmentID);
                    TempData["SuccessMessage2"] = notificationsSent
                        ? "The course has been confirmed successfully. Once sessions have been scheduled, they can be viewed in <a href=\"/Child/MySchedules\">Schedules</a>."
                        : "The course was confirmed successfully. Once sessions have been scheduled, they can be viewed in <a href=\"/Child/MySchedules\">Schedules</a>. However, one or more notification emails could not be sent.";
                }




               


            }

            return RedirectToAction("MyConfirmations");
        }

        private async Task RemovePendingCourseRegistrationAsync(int childId, int courseId)
        {
            var enrollmentId = await _courseEnrollmentService
                .GetEnrollmentIdByChildAndCourseAsync(courseId, childId, "Registered");

            if (!enrollmentId.HasValue)
            {
                TempData["ErrorMessage2"] = "This registration is no longer available for removal.";
                return;
            }

            var feeRemoved = await _feeService.DeleteCourseFeeAsync(enrollmentId.Value);
            var enrollmentRemoved = feeRemoved
                && await _courseEnrollmentService.RemoveRegisteredEnrollmentAsync(enrollmentId.Value);

            TempData[enrollmentRemoved ? "SuccessMessage2" : "ErrorMessage2"] = enrollmentRemoved
                ? "Registration removed successfully."
                : "The registration could not be removed.";
        }






        [Authorize(Roles = "Child")]
        [RequiresFeature(FeatureCodes.ActivityManagement)]
        [HttpPost("UpdateActivityToConform")]

        public async Task<IActionResult> UpdateActivityToConform(ActivityEnrollmentViewModel model, string actionType)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null)
                return Unauthorized();

            var child = await _childService.GetByIdAsync(user.Id);

            if (child == null)
                return NotFound("Child not found.");

            var enrollment = (await _activityEnrollmentService
                .GetAllEnrollmentsViewByChildAsync(child.ChildID))
                .FirstOrDefault(e => e.EnrollmentID == model.EnrollmentID);

            if (enrollment == null || enrollment.Status != "Registered")
            {
                TempData["ErrorMessage3"] = "This activity registration is no longer available for confirmation or removal.";
                return RedirectToAction("MyConfirmations");
            }

            if (actionType == "Delete")
            {
                if (!_currentTenant.HasFeature(FeatureCodes.SelfServiceRegistrationCancellation))
                {
                    TempData["ErrorMessage3"] = "Self-service registration cancellation is not enabled for this organization.";
                    return RedirectToAction("MyConfirmations");
                }

                var feeRemoved = await _feeService.DeleteActivityFeeAsync(model.EnrollmentID);
                var enrollmentRemoved = feeRemoved
                    && await _activityEnrollmentService.RemoveRegisteredEnrollmentAsync(model.EnrollmentID);

                TempData[enrollmentRemoved ? "SuccessMessage3" : "ErrorMessage3"] = enrollmentRemoved
                    ? "The activity registration was removed successfully."
                    : "The activity registration could not be removed.";
            }
            else if (actionType == "Confirm")
            {
                // Handle Confirm logic

                //Upon confirmation, deduct the cost from child's balance
                //if(model.Fee.PaymentModel == "Token")

                bool result1 = true;

                if (model.PaymentModel == "Token")
                {
                    if (!model.TotalCost.HasValue)
                    {
                        TempData["ErrorMessage3"] = "The token fee amount could not be found.";
                        return RedirectToAction("MyConfirmations");
                    }

                    result1 = await _balanceService.DeductActivityCostAsync(child.ChildID, model.ActivityID, model.EnrollmentID, model.TotalCost.Value, user.Id);
                }
                bool result2 = await _activityEnrollmentService.UpdateActivityEnrollmentStatusToConfirmedAsync(model.EnrollmentID);

                bool result3 = true;


                if (model.PaymentModel == "Token")
                {
                    result3 = await _feeService.UpdateActivityIsPaidAsync(model.EnrollmentID, user.Id);
                }

                if (result1 && result2 && result3)
                {
                    var notificationSent = await NotifyActivityConfirmedAsync(child, model.ActivityID);
                    TempData["SuccessMessage3"] = notificationSent
                        ? "The activity has been confirmed successfully. Please check your <a href=\"/Child/MySchedules\">Schedules</a>."
                        : "The activity has been confirmed successfully. Please check your <a href=\"/Child/MySchedules\">Schedules</a>. The organization notification email could not be sent.";
                }

                    
            }

            return RedirectToAction("MyConfirmations");
        }

        private async Task<bool> NotifyGroupCourseConfirmedAsync(Child child, int courseId)
        {
            try
            {
                var course = await _courseService.GetAsync(courseId);
                var delivery = await _emailNotifications.SendGroupCourseConfirmedAsync(
                    new CourseConfirmedEmailData(
                        child.Name,
                        course.Title,
                        course.CourseType,
                        $"/Child/ManageSessionRegistrations?childId={child.ChildID}&courseId={course.CourseID}",
                        course.Coach?.Name));

                return delivery.IsSuccessful;
            }
            catch (Exception exception)
            {
                _logger.LogError(
                    exception,
                    "Group course confirmation notification failed. ChildId={ChildId}, CourseId={CourseId}",
                    child.ChildID,
                    courseId);
                return false;
            }
        }

        private async Task<bool> NotifyPrivateCourseConfirmedAsync(Child child, int courseId, int enrollmentId)
        {
            try
            {
                var course = await _courseService.GetAsync(courseId);
                var delivery = await _emailNotifications.SendPrivateCourseConfirmedAsync(
                    course.Coach?.User?.Email,
                    new CourseConfirmedEmailData(
                        child.Name,
                        course.Title,
                        course.CourseType,
                        $"/Child/ManageRegistrations/{child.ChildID}",
                        course.Coach?.Name,
                        $"/Coach/ManageSchedules/{child.ChildID}?courseId={course.CourseID}&enrollmentId={enrollmentId}"));

                return delivery.IsSuccessful;
            }
            catch (Exception exception)
            {
                _logger.LogError(
                    exception,
                    "Private course confirmation notification failed. ChildId={ChildId}, CourseId={CourseId}",
                    child.ChildID,
                    courseId);
                return false;
            }
        }

        private async Task<bool> NotifyActivityConfirmedAsync(Child child, int activityId)
        {
            try
            {
                var activity = await _activityService.GetAsync(activityId);
                var delivery = await _emailNotifications.SendActivityConfirmedAsync(
                    new ActivityConfirmedEmailData(
                        child.Name,
                        activity.Title,
                        $"/Child/ManageRegistrations/{child.ChildID}",
                        DateTime.SpecifyKind(activity.ScheduledAt, DateTimeKind.Utc),
                        activity.ScheduledTimeZoneId ?? TimeZoneService.DefaultTimeZoneId));

                return delivery.IsSuccessful;
            }
            catch (Exception exception)
            {
                _logger.LogError(
                    exception,
                    "Activity confirmation notification failed. ChildId={ChildId}, ActivityId={ActivityId}",
                    child.ChildID,
                    activityId);
                return false;
            }
        }

        [Authorize(Roles = "Admin, Staff, Child")]
        [HttpGet("MyCalendar")]
        public async Task<IActionResult> MyCalendar(int? childId = null)
        {
            if (User.IsInRole("Child"))
            {
                ViewBag.ChildID = null;
                ViewBag.CalendarTitle = "My Calendar";
                ViewBag.ShowChildListLink = false;
                return View();
            }

            if (!childId.HasValue)
                return RedirectToAction(nameof(List));

            Child child;
            try
            {
                child = await _childService.GetAsync(childId.Value);
            }
            catch (KeyNotFoundException)
            {
                return NotFound();
            }

            ViewBag.ChildID = child.ChildID;
            ViewBag.CalendarTitle = $"{child.Name} Calendar";
            ViewBag.ShowChildListLink = true;
            return View();
        }

        [Authorize(Roles = "Admin, Staff, Child")]
        [HttpGet("GetChildSchedules")]
        public async Task<IActionResult> GetChildSchedules(int? childId = null)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null)
                return Unauthorized();

            Child child;
            if (User.IsInRole("Child"))
            {
                // A Child can only load their own calendar, regardless of any
                // childId supplied in the query string.
                var currentChild = await _childService.GetByIdAsync(user.Id);
                if (currentChild == null)
                    return NotFound();

                child = currentChild;
            }
            else
            {
                if (!childId.HasValue)
                    return BadRequest($"Please select a {_currentTenant.Terminology.ParticipantSingular.ToLowerInvariant()}.");

                try
                {
                    child = await _childService.GetAsync(childId.Value);
                }
                catch (KeyNotFoundException)
                {
                    return NotFound();
                }
            }

            var schedules = await _calendarService.GetChildCalendar(child.ChildID);

            foreach (var schedule in schedules)
            {
                schedule.Start = _timeZoneService.ConvertUtcToLocal(schedule.Start, user.TimeZoneId);
                schedule.End = _timeZoneService.ConvertUtcToLocal(schedule.End, user.TimeZoneId);
            }
           
            return Json(schedules);
        }


        //[Authorize(Roles = "Staff")]
        //[HttpPost]
        //public async Task<IActionResult> UpdateScheduledSessions(ManageSessionRegistrationsViewModel model)
        //{
        //    try
        //    {
        //        foreach (var session in model.AllSessions)
        //        {
        //            var enrollment = await _courseEnrollmentService.GetAsync(session.EnrollmentID);

        //            if (enrollment != null)
        //            {
        //                enrollment.Status = session.Status;
        //                enrollment.StaffNote = session.StaffNote;
        //                enrollment.UpdatedDate = DateTime.UtcNow;
        //                var result = await _courseEnrollmentService.UpdateSessionAsync(enrollment);
        //            }
        //        }
        //    }
        //    catch (Exception ex)
        //    {
        //        TempData["ErrorMessage2"] = $"{ex.Message}";
        //        return RedirectToAction("ManageSessionRegistrations", new { childId = model.ChildID, courseId = model.CourseID });
        //    }

        //    return RedirectToAction("ManageSessionRegistrations", new { childId = model.ChildID, courseId = model.CourseID });
        //}


    }
}




