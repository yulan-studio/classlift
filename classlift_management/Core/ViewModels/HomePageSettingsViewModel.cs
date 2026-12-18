using System.ComponentModel.DataAnnotations;
using Core.Constants;

namespace Core.ViewModels
{
    public class HomePageSettingsViewModel
    {
        [Required(ErrorMessage = "Please enter the page URL.")]
        [StringLength(2048)]
        [Display(Name = "Page URL")]
        public string PageUrl { get; set; } = OrganizationHomePageDefaults.Url;
    }
}
