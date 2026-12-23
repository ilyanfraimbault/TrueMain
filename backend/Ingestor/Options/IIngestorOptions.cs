using Observability.Configuration;

namespace Ingestor.Options;

/// <summary>
/// An options class the Ingestor binds from one configuration section — the Ingestor's
/// counterpart of the Api's <c>IApiOptions</c>. Its range rules live on the class as data
/// annotations, checked by its source-generated validator in <c>OptionsValidators.cs</c>.
/// </summary>
public interface IIngestorOptions
{
    static abstract string Section { get; }

    /// <summary>The section's entry on the admin configuration page, or null when it is not shown.</summary>
    static virtual EffectiveConfigurationSectionDescriptor? ConfigurationPage => null;
}
