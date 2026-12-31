using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace FieldOps.SharedKernel.Globalization;

/// <summary>
/// A resource of translated API messages, keyed by the English text. Each module registers its own resource
/// with <see cref="MessageTranslationServices.AddMessageResource{TResource}"/>.
/// </summary>
public sealed record MessageResource(Type ResourceType);

/// <summary>
/// Translates fixed English API messages (error details, titles, field errors) into the language of the current
/// request (<see cref="System.Globalization.CultureInfo.CurrentUICulture"/>). Messages without a translation are
/// returned unchanged, so a missing entry falls back to English instead of failing the request.
/// </summary>
/// <remarks>
/// Business errors keep their English text, so logs stay in one language; translation happens only when the
/// response is written. Messages that contain values are composed by a localizer where they are built instead.
/// </remarks>
public sealed class MessageTranslator(IStringLocalizerFactory localizerFactory, IEnumerable<MessageResource> resources)
{
    private readonly IStringLocalizer[] _localizers =
        [.. resources.Select(resource => localizerFactory.Create(resource.ResourceType))];

    public string Translate(string message)
    {
        ArgumentNullException.ThrowIfNull(message);

        foreach (var localizer in _localizers)
        {
            var translation = localizer[message];
            if (!translation.ResourceNotFound)
            {
                return translation.Value;
            }
        }

        return message;
    }
}

public static class MessageTranslationServices
{
    /// <summary>Adds a module's translated messages to the <see cref="MessageTranslator"/>.</summary>
    public static IServiceCollection AddMessageResource<TResource>(this IServiceCollection services) =>
        services.AddSingleton(new MessageResource(typeof(TResource)));
}
