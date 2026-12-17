using Serilog.Core;
using Serilog.Events;
using StarBank.BackOffice.Commun.Journal;

namespace StarBank.BackOffice.Journal;

/// <summary>
/// Dernier rempart avant l'écriture du journal : toute propriété texte contenant un e-mail
/// ou un numéro de téléphone est masquée (« +229 01 •• •• 45 12 », « a.h•••••@mail.bj »).
/// </summary>
public sealed class MasquageEnricher : ILogEventEnricher
{
    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        foreach (var (nom, valeur) in logEvent.Properties.ToList())
        {
            var masquee = Masquer(valeur);
            if (!ReferenceEquals(masquee, valeur)) logEvent.AddOrUpdateProperty(new LogEventProperty(nom, masquee));
        }
    }

    private static LogEventPropertyValue Masquer(LogEventPropertyValue valeur) => valeur switch
    {
        ScalarValue { Value: string s } when Masquage.Texte(s) is var m && m != s => new ScalarValue(m),
        SequenceValue seq when seq.Elements.Select(Masquer).ToList() is var el && !el.SequenceEqual(seq.Elements) => new SequenceValue(el),
        StructureValue st when st.Properties.Select(p => new LogEventProperty(p.Name, Masquer(p.Value))).ToList() is var props
                               && props.Zip(st.Properties).Any(z => !ReferenceEquals(z.First.Value, z.Second.Value))
            => new StructureValue(props, st.TypeTag),
        _ => valeur
    };
}
