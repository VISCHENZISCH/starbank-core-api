using Microsoft.EntityFrameworkCore;
using StarBank.Api.Tests.Infrastructure;
using StarBank.Domain.Enums;

namespace StarBank.Api.Tests.Auth;

/// <summary>Administrateur initial créé au démarrage depuis la section Amorcage:Administrateur.</summary>
public class AmorcageTests
{
    [Fact]
    public async Task L_administrateur_initial_a_un_mot_de_passe_provisoire()
    {
        await using var usine = new UsineApi();
        usine.Configuration["Amorcage:Administrateur:Login"] = "admin.init";
        usine.Configuration["Amorcage:Administrateur:MotDePasse"] = UsineApi.MotDePasse;
        _ = usine.Services; // démarre l'hôte, donc l'amorçage

        var admin = await usine.BaseAsync(db => db.Employes.SingleAsync(e => e.Login == "admin.init"));

        Assert.Equal(Role.Administrateur, admin.Role);
        Assert.True(admin.Actif);
        // Le mot de passe vient de la configuration (connu de qui déploie) : il doit être changé à la première connexion.
        Assert.True(admin.DoitChangerMotDePasse);
    }
}
