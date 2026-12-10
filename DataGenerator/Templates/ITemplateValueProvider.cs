namespace Akov.DataGenerator.Templates;

/// <summary>
/// Supplies the list of values behind a template placeholder such as <c>[resource:Firstnames]</c>.
/// A provider named <c>pool</c> handles every <c>[pool:argument]</c> placeholder; one of its values is picked
/// with the generator's seeded random. An optional <c>:min-max</c> suffix filters the values by length.
/// </summary>
public interface ITemplateValueProvider
{
    /// <summary>
    /// The placeholder prefix, for example <c>resource</c>.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Returns the values for the argument. Return the same list instance while the content is unchanged,
    /// so that filtered views can be cached. The order of the values must be stable for reproducible output.
    /// </summary>
    IReadOnlyList<string> GetValues(string argument);
}
