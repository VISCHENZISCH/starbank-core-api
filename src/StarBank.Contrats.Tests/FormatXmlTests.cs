using System.Reflection;
using System.Xml.Serialization;
using StarBank.Application.Administration;
using StarBank.Application.Audit;
using StarBank.Application.Auth;
using StarBank.Application.Clients;
using StarBank.Application.Comptes;
using StarBank.Application.Conseil;
using StarBank.Application.Controle;
using StarBank.Application.Employes;
using StarBank.Application.Guichet;
using StarBank.Application.Sessions;
using StarBank.Application.Transactions;
using StarBank.BackOffice.Commun.Securite;
using Admin = StarBank.BackOffice.Administration.ApiCore;
using Auth = StarBank.BackOffice.Commun.ApiCore.Auth;
using Compta = StarBank.BackOffice.Comptabilite.ApiCore;
using Conseil = StarBank.BackOffice.Conseil.ApiCore;
using Domaine = StarBank.Domain.Enums;
using Guichet = StarBank.BackOffice.Guichet.ApiCore;
using RH = StarBank.BackOffice.RH.ApiCore;
using Tableau = StarBank.BackOffice.Commun.ApiCore.TableauDeBord;

namespace StarBank.Contrats.Tests;

/// <summary>
/// Le back-office recopie les contrats XML de l'API sans la référencer. XmlSerializer ignore un élément inconnu et laisse à
/// zéro un élément absent : un nom qui diverge ne lève aucune erreur, il affiche « 0 FCFA ». Ces tests comparent les deux copies.
/// </summary>
public class FormatXmlTests
{
    [Theory]
    // Réponses lues par le back-office.
    [InlineData(typeof(Auth.Defi), typeof(DefiDto))]
    [InlineData(typeof(Auth.Authentification), typeof(AuthentificationDto))]
    [InlineData(typeof(Auth.ResultatVerification), typeof(ResultatVerificationDto))]
    [InlineData(typeof(Tableau.TableauDeBordXml), typeof(TableauDeBordDto))]
    [InlineData(typeof(Conseil.PortefeuilleClientsXml), typeof(PortefeuilleClientsDto))]
    [InlineData(typeof(Conseil.FicheClientXml), typeof(FicheClientDto))]
    [InlineData(typeof(Conseil.PortefeuilleComptesXml), typeof(PortefeuilleComptesDto))]
    [InlineData(typeof(Conseil.DetailCompteXml), typeof(DetailCompteDto))]
    [InlineData(typeof(Conseil.PortefeuilleAccesXml), typeof(PortefeuilleAccesDto))]
    [InlineData(typeof(Conseil.NombreDemandesXml), typeof(NombreDemandesDto))]
    [InlineData(typeof(Conseil.ClientCreeXml), typeof(ClientDto))]
    [InlineData(typeof(Conseil.CompteCreeXml), typeof(CompteDto))]
    [InlineData(typeof(Conseil.CoordonneesModifieesXml), typeof(CoordonneesModifieesDto))]
    [InlineData(typeof(Guichet.CaisseXml), typeof(CaisseDto))]
    [InlineData(typeof(Guichet.CompteGuichetXml), typeof(CompteGuichetDto))]
    [InlineData(typeof(Guichet.ComptesGuichetXml), typeof(ComptesGuichetDto))]
    [InlineData(typeof(Guichet.ResultatOperationXml), typeof(ResultatOperationDto))]
    [InlineData(typeof(Compta.TransactionsEnAttenteXml), typeof(TransactionsEnAttenteDto))]
    [InlineData(typeof(Compta.DecisionXml), typeof(DecisionTransactionDto))]
    [InlineData(typeof(Compta.PageDecisionsXml), typeof(PageDecisionsDto))]
    [InlineData(typeof(Compta.OperationsExecuteesXml), typeof(OperationsExecuteesDto))]
    [InlineData(typeof(Compta.ControleInterneXml), typeof(ControleInterneDto))]
    [InlineData(typeof(Compta.PointsAControlerXml), typeof(PointsAControlerDto))]
    [InlineData(typeof(RH.EmployeXml), typeof(EmployeDto))]
    [InlineData(typeof(RH.EmployesXml), typeof(EmployeListeDto))]
    [InlineData(typeof(RH.JournalXml), typeof(JournalEmployeDto))]
    [InlineData(typeof(Admin.StatistiquesXml), typeof(StatistiquesDto))]
    [InlineData(typeof(Admin.SessionsXml), typeof(SessionListeDto))]
    [InlineData(typeof(Admin.ConnexionsXml), typeof(ConnexionsDto))]
    [InlineData(typeof(Admin.PortefeuillesXml), typeof(PortefeuillesDto))]
    [InlineData(typeof(Admin.PortefeuilleTransfereXml), typeof(PortefeuilleTransfereDto))]
    [InlineData(typeof(Conseil.TransactionCreeXml), typeof(TransactionDto))]
    [InlineData(typeof(Admin.EchecsConnexionXml), typeof(EchecsConnexionDto))]
    [InlineData(typeof(Admin.JournalAuditXml), typeof(JournalAuditListeDto))]
    [InlineData(typeof(Admin.ParametresXml), typeof(ParametresDto))]
    [InlineData(typeof(Admin.VerificationExportXml), typeof(VerificationExportDto))]
    // Requêtes envoyées par le back-office.
    [InlineData(typeof(Auth.ConnexionRequete), typeof(ConnexionRequest))]
    [InlineData(typeof(Auth.SecondFacteurRequete), typeof(SecondFacteurRequest))]
    [InlineData(typeof(Auth.VerificationRequete), typeof(VerificationRequest))]
    [InlineData(typeof(Auth.ChangementMotDePasseRequete), typeof(ChangerMotDePasseRequest))]
    [InlineData(typeof(Auth.ChoixMotDePasseRequete), typeof(ChoisirMotDePasseRequest))]
    [InlineData(typeof(RH.ModificationCourrielRequete), typeof(ModifierCourrielRequest))]
    [InlineData(typeof(Admin.TransfertPortefeuilleRequete), typeof(TransfererPortefeuilleRequest))]
    [InlineData(typeof(Compta.ClotureAbsentRequete), typeof(CloturerPourAbsentRequest))]
    [InlineData(typeof(Conseil.NouvelleTransactionRequete), typeof(NouvelleTransactionRequest))]
    [InlineData(typeof(Conseil.DecisionAccesRequete), typeof(DecisionAccesRequest))]
    [InlineData(typeof(Conseil.NouveauClientRequete), typeof(NouveauClientRequest))]
    [InlineData(typeof(Conseil.OuvertureCompteRequete), typeof(OuvrirCompteRequest))]
    [InlineData(typeof(Conseil.ModificationCoordonneesRequete), typeof(ModifierCoordonneesRequest))]
    [InlineData(typeof(Guichet.OuvertureCaisseRequete), typeof(OuvertureCaisseRequest))]
    [InlineData(typeof(Guichet.ClotureCaisseRequete), typeof(ClotureCaisseRequest))]
    [InlineData(typeof(Guichet.OperationGuichetRequete), typeof(OperationGuichetRequest))]
    [InlineData(typeof(Compta.ExplicationEcartRequete), typeof(ExpliquerEcartRequest))]
    [InlineData(typeof(Compta.ValidationRequete), typeof(ValiderTransactionRequest))]
    [InlineData(typeof(Compta.RejetRequete), typeof(RejeterTransactionRequest))]
    [InlineData(typeof(RH.NouvelEmployeRequete), typeof(NouvelEmployeRequest))]
    [InlineData(typeof(RH.ChangementEtatRequete), typeof(ChangementEtatRequest))]
    [InlineData(typeof(RH.ChangementRoleRequete), typeof(ChangerRoleRequest))]
    [InlineData(typeof(RH.ReinitialisationRequete), typeof(ReinitialiserMotDePasseRequest))]
    public void Chaque_champ_du_back_office_existe_dans_l_API(Type backOffice, Type api)
    {
        Assert.Equal(Racine(api), Racine(backOffice));
        var ecarts = new List<string>();
        Comparer(backOffice, api, backOffice.Name, ecarts);
        Assert.Empty(ecarts);
    }

    /// <summary>Le back-office range sans bruit une valeur inconnue dans une valeur par défaut : les deux listes doivent être les mêmes.</summary>
    [Theory]
    [InlineData(typeof(Conseil.TypeCompte), typeof(Domaine.TypeCompte))]
    [InlineData(typeof(Conseil.TypeClient), typeof(Domaine.TypeClient))]
    [InlineData(typeof(Conseil.PieceIdentite), typeof(Domaine.TypePiece))]
    [InlineData(typeof(Conseil.OrigineDepot), typeof(Domaine.OrigineDepot))]
    [InlineData(typeof(Conseil.StatutCompte), typeof(StatutCompteConseil))]
    [InlineData(typeof(Conseil.SensMouvement), typeof(SensMouvement))]
    [InlineData(typeof(Conseil.AccesEnLigne), typeof(EtatAccesClient))]
    [InlineData(typeof(Conseil.FiltreClients), typeof(FiltreClients))]
    [InlineData(typeof(Conseil.FiltreAcces), typeof(FiltreAcces))]
    [InlineData(typeof(Guichet.TypeCompteGuichet), typeof(Domaine.TypeCompte))]
    [InlineData(typeof(Guichet.TypePiece), typeof(Domaine.TypePiece))]
    [InlineData(typeof(Guichet.StatutCaisse), typeof(StatutCaisse))]
    [InlineData(typeof(Guichet.StatutOperationGuichet), typeof(Domaine.StatutTransaction))]
    [InlineData(typeof(Tableau.PeriodeTableau), typeof(PeriodeTableau))]
    [InlineData(typeof(Tableau.EchelleEncours), typeof(EchelleEncours))]
    [InlineData(typeof(Tableau.TypeTache), typeof(TypeTache))]
    [InlineData(typeof(Tableau.SensOperation), typeof(SensActivite))]
    [InlineData(typeof(Tableau.StatutOperation), typeof(StatutActivite))]
    public void Les_valeurs_enumerees_sont_les_memes(Type backOffice, Type api) =>
        Assert.Equal(Enum.GetNames(api).Order(), Enum.GetNames(backOffice).Order());

    [Fact]
    public void Les_roles_sont_les_memes() =>
        Assert.Equal(Enum.GetNames<Domaine.Role>().Order(),
            typeof(RolesApi).GetFields(BindingFlags.Public | BindingFlags.Static).Select(f => (string)f.GetValue(null)!).Order());

    // ---------- Comparaison ----------

    private static string Racine(Type t) => t.GetCustomAttribute<XmlRootAttribute>()?.ElementName is { Length: > 0 } nom ? nom : t.Name;

    private sealed record Champ(string Nom, string Forme, string? Article, Type Type);

    private static Champ Decrire(PropertyInfo p)
    {
        if (p.GetCustomAttribute<XmlAttributeAttribute>() is { } a)
            return new(a.AttributeName is { Length: > 0 } n ? n : p.Name, "attribut", null, p.PropertyType);
        if (p.PropertyType.IsGenericType && p.PropertyType.GetGenericTypeDefinition() == typeof(List<>))
        {
            var article = p.PropertyType.GetGenericArguments()[0];
            if (p.GetCustomAttribute<XmlElementAttribute>() is { } e)
                return new(e.ElementName is { Length: > 0 } n ? n : p.Name, "éléments répétés", null, article);
            return new(p.GetCustomAttribute<XmlArrayAttribute>()?.ElementName is { Length: > 0 } t ? t : p.Name, "liste",
                p.GetCustomAttribute<XmlArrayItemAttribute>()?.ElementName, article);
        }
        return new(p.GetCustomAttribute<XmlElementAttribute>()?.ElementName is { Length: > 0 } nom ? nom : p.Name, "élément", null, p.PropertyType);
    }

    private static IEnumerable<PropertyInfo> Proprietes(Type t) =>
        t.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.CanWrite && p.GetCustomAttribute<XmlIgnoreAttribute>() is null);

    private static void Comparer(Type backOffice, Type api, string chemin, List<string> ecarts)
    {
        var connus = Proprietes(api).Select(Decrire).ToDictionary(c => c.Nom);
        foreach (var champ in Proprietes(backOffice).Select(Decrire))
        {
            var ici = $"{chemin}/{champ.Nom}";
            if (!connus.TryGetValue(champ.Nom, out var autre)) { ecarts.Add($"{ici} : absent de {api.Name}"); continue; }
            if (champ.Forme != autre.Forme || champ.Article != autre.Article)
                ecarts.Add($"{ici} : {champ.Forme} {champ.Article} contre {autre.Forme} {autre.Article}");
            var (a, b) = (Nullable.GetUnderlyingType(champ.Type) ?? champ.Type, Nullable.GetUnderlyingType(autre.Type) ?? autre.Type);
            // Une valeur simple lue en texte convient toujours ; un nombre, une date ou un identifiant doivent être du même type.
            var simple = a.IsPrimitive || a.IsEnum || a == typeof(string) || a == typeof(decimal) || a == typeof(DateTime) || a == typeof(Guid);
            if (!simple) Comparer(a, b, ici, ecarts);
            else if (a.IsEnum ? !(b.IsEnum && Enum.GetNames(a).Order().SequenceEqual(Enum.GetNames(b).Order())) : a != typeof(string) && a != b)
                ecarts.Add($"{ici} : {a.Name} contre {b.Name}");
            // Un champ facultatif de l'API lu dans un type obligatoire : XmlSerializer échouerait sur xsi:nil.
            if (champ.Type.IsValueType && Nullable.GetUnderlyingType(champ.Type) is null && Nullable.GetUnderlyingType(autre.Type) is not null
                && !backOffice.Name.EndsWith("Requete", StringComparison.Ordinal))
                ecarts.Add($"{ici} : facultatif dans l'API, obligatoire ici");
        }
    }
}
