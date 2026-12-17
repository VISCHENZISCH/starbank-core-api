using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using StarBank.BackOffice.Commun.Securite;

namespace StarBank.BackOffice.Tests.Ossature;

public class PoliciesTests
{
    private static readonly IAuthorizationService Autorisation = new ServiceCollection()
        .AddLogging()
        .AddAuthorization(PoliciesBackOffice.Configurer)
        .BuildServiceProvider()
        .GetRequiredService<IAuthorizationService>();

    private static ClaimsPrincipal Employe(string? role)
    {
        if (role is null) return new ClaimsPrincipal(new ClaimsIdentity());
        return new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, role)], "test"));
    }

    public static TheoryData<string, string, bool> Matrice()
    {
        var attendu = new Dictionary<string, string>
        {
            [NomsPolicies.Guichet] = RolesApi.Guichetier,
            [NomsPolicies.Conseiller] = RolesApi.Conseiller,
            [NomsPolicies.Comptable] = RolesApi.Comptable,
            [NomsPolicies.RH] = RolesApi.RH,
            [NomsPolicies.Admin] = RolesApi.Administrateur,
        };
        string[] roles = [RolesApi.Guichetier, RolesApi.Conseiller, RolesApi.Comptable, RolesApi.RH, RolesApi.Administrateur];
        var donnees = new TheoryData<string, string, bool>();
        foreach (var policy in NomsPolicies.Toutes)
            foreach (var role in roles)
                donnees.Add(policy, role, role == attendu[policy] || role == RolesApi.Administrateur);
        return donnees;
    }

    [Theory]
    [MemberData(nameof(Matrice))]
    public async Task Chaque_policy_n_accepte_que_son_role_et_l_administrateur(string policy, string role, bool autorise)
    {
        var resultat = await Autorisation.AuthorizeAsync(Employe(role), policy);
        Assert.Equal(autorise, resultat.Succeeded);
    }

    [Theory]
    [MemberData(nameof(Polices))]
    public async Task Aucune_policy_n_accepte_un_visiteur_anonyme(string policy)
    {
        Assert.False((await Autorisation.AuthorizeAsync(Employe(null), policy)).Succeeded);
    }

    public static TheoryData<string> Polices() => new(NomsPolicies.Toutes);

    [Fact]
    public void La_policy_de_repli_exige_un_employe_authentifie()
    {
        var options = new AuthorizationOptions();
        PoliciesBackOffice.Configurer(options);
        Assert.NotNull(options.FallbackPolicy);
        Assert.Contains(options.FallbackPolicy!.Requirements,
            r => r is Microsoft.AspNetCore.Authorization.Infrastructure.DenyAnonymousAuthorizationRequirement);
    }

    [Fact]
    public async Task Un_role_inconnu_n_ouvre_aucun_module()
    {
        foreach (var policy in NomsPolicies.Toutes)
            Assert.False((await Autorisation.AuthorizeAsync(Employe("Stagiaire"), policy)).Succeeded);
    }
}
