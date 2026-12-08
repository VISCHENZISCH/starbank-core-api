namespace StarBank.Application.Common;

public class NotFoundException(string ressource, object cle)
    : Exception($"{ressource} '{cle}' introuvable.");
