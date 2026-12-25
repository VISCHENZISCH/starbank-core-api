using System.Net.Mail;

namespace StarBank.BackOffice.Commun.Formatage;

/// <summary>Adresse e-mail saisie dans un formulaire, d'un client ou d'un employé.</summary>
public static class AdresseCourriel
{
    public const int Max = 255;
    public const string Erreur = "Vérifiez l'adresse e-mail, ex. prenom.nom@mail.bj.";

    public static bool Valide(string adresse) =>
        adresse.Length <= Max && MailAddress.TryCreate(adresse, out var a) && a.Address == adresse && adresse.Split('@')[1].Contains('.');
}
