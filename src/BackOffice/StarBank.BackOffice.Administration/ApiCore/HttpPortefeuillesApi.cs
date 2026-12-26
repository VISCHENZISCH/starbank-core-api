using System.Net;
using System.Xml.Serialization;
using StarBank.BackOffice.Commun.ApiCore;

namespace StarBank.BackOffice.Administration.ApiCore;

/// <summary>Répartition des clients via l'API Core, en XML avec le jeton de l'administrateur.</summary>
public sealed class HttpPortefeuillesApi(HttpClient http) : XmlApiClient(http), IPortefeuillesApi
{
    public async Task<RepartitionClients> LireAsync(CancellationToken ct)
    {
        var x = await GetAsync<PortefeuillesXml>("api/admin/portefeuilles", ct);
        return new RepartitionClients(x.SansConseiller,
            x.Elements.Select(p => new PortefeuilleConseiller(p.EmployeId, p.Matricule, p.Nom, p.Login, p.Role, p.Actif, p.Clients)).ToList());
    }

    public async Task<ResultatTransfert> TransfererAsync(Guid? de, Guid vers, string motif, CancellationToken ct)
    {
        try
        {
            var x = await PostAsync<TransfertPortefeuilleRequete, PortefeuilleTransfereXml>("api/admin/portefeuilles/transfert",
                new TransfertPortefeuilleRequete { DeId = de, VersId = vers, Motif = motif }, ct);
            return new ResultatTransfert(x.Clients);
        }
        catch (ApiCoreException e) when (e.EstRefusMetier || e.Statut is HttpStatusCode.Conflict or HttpStatusCode.NotFound)
        {
            return new ResultatTransfert(0, e.Probleme?.Detail ?? "L'API Core a refusé le transfert.");
        }
    }
}

// Copies des contrats XML de l'API Core (StarBank.Application.Clients).

[XmlRoot("Portefeuilles")]
public sealed class PortefeuillesXml
{
    public int SansConseiller { get; set; }

    [XmlElement("Portefeuille")]
    public List<PortefeuilleXml> Elements { get; set; } = [];
}

[XmlType("Portefeuille")]
public sealed class PortefeuilleXml
{
    public Guid EmployeId { get; set; }
    public string Matricule { get; set; } = string.Empty;
    public string Nom { get; set; } = string.Empty;
    public string Login { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public bool Actif { get; set; }
    public int Clients { get; set; }
}

[XmlRoot("TransfertPortefeuille")]
public sealed class TransfertPortefeuilleRequete
{
    public Guid? DeId { get; set; }
    public Guid? VersId { get; set; }
    public string Motif { get; set; } = string.Empty;

    // Élément absent (et non xsi:nil) pour les clients sans conseiller.
    public bool ShouldSerializeDeId() => DeId.HasValue;
}

[XmlRoot("PortefeuilleTransfere")]
public sealed class PortefeuilleTransfereXml
{
    public int Clients { get; set; }
}
