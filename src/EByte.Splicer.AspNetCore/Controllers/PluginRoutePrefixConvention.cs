using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationModels;

namespace EByte.Splicer.AspNetCore.Controllers;

/// <summary>
/// Puts every plug-in controller's routes below the plug-in's own prefix, such as
/// <c>api/ebyte.postgres/</c>, so that plug-ins do not collide with each other or with the host by
/// accident. Absolute routes (<c>/x</c>, <c>~/x</c>, <c>/~/x</c>) are put below the prefix as well.
/// MVC applies the convention whenever it rebuilds its actions. It is no security boundary: MVC
/// applies a controller's own conventions afterwards, and they can change its routes again.
/// </summary>
/// <param name="template">The prefix template with the <c>[plugin]</c> placeholder.</param>
/// <param name="findKey">Gets the key of the loaded plug-in that an assembly belongs to, or null for other assemblies.</param>
internal sealed class PluginRoutePrefixConvention(string template, Func<Assembly, string?> findKey) : IApplicationModelConvention
{
    /// <summary>The placeholder for the plug-in key in the prefix template.</summary>
    public const string Placeholder = "[plugin]";

    /// <summary>Gets the route prefix of a plug-in: the template with the key in lower case.</summary>
    /// <param name="template">The prefix template.</param>
    /// <param name="key">The plug-in key.</param>
    /// <returns>The prefix.</returns>
    public static string Prefix(string template, string key)
        => template.Replace(Placeholder, key.ToLowerInvariant(), StringComparison.Ordinal);

    /// <inheritdoc />
    public void Apply(ApplicationModel application)
    {
        foreach (var controller in application.Controllers)
        {
            if (findKey(controller.ControllerType.Assembly) is not { } key)
            {
                continue;
            }

            var prefix = new AttributeRouteModel(new RouteAttribute(Prefix(template, key)));
            if (controller.Selectors.All(s => s.AttributeRouteModel is null))
            {
                if (controller.Selectors.Count == 0)
                {
                    controller.Selectors.Add(new SelectorModel());
                }

                foreach (var selector in controller.Selectors)
                {
                    selector.AttributeRouteModel = new AttributeRouteModel(prefix);
                }
            }
            else
            {
                Below(prefix, controller.Selectors.Where(s => s.AttributeRouteModel is not null), keepAbsolute: false);
            }

            // An absolute action route skips the controller's route, so it must stay absolute.
            Below(prefix, controller.Actions.SelectMany(a => a.Selectors).Where(s => s.AttributeRouteModel?.IsAbsoluteTemplate == true), keepAbsolute: true);
        }
    }

    private static void Below(AttributeRouteModel prefix, IEnumerable<SelectorModel> selectors, bool keepAbsolute)
    {
        foreach (var selector in selectors)
        {
            var route = selector.AttributeRouteModel!;
            var relative = new AttributeRouteModel(route) { Template = route.Template?.TrimStart('~', '/') };
            var combined = AttributeRouteModel.CombineAttributeRouteModel(prefix, relative)!;
            if (keepAbsolute)
            {
                combined.Template = "/" + combined.Template;
            }

            selector.AttributeRouteModel = combined;
        }
    }
}
