using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;
using StarBank.BackOffice.Administration.Supervision;

namespace StarBank.BackOffice.Administration.Areas.Administration.Pages;

/// <summary>Postes autorisés, en lecture : la modification se fait dans la configuration du serveur.</summary>
public class PostesModel(IOptions<ConfigurationPostes> options) : PageModel
{
    public ConfigurationPostes Postes => options.Value;
}
