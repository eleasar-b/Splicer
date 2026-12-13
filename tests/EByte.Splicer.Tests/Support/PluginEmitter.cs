using System.Reflection;
using System.Reflection.Emit;
using Microsoft.Extensions.DependencyInjection;

namespace EByte.Splicer.Tests.Support;

/// <summary>Writes minimal plug-in assemblies with a chosen <see cref="SplicerPluginAttribute"/>, for tests of the plug-in identity.</summary>
internal static class PluginEmitter
{
    /// <summary>
    /// Writes <c>{root}/{name}/{name}.dll</c>, version 1.2.3.0, with a plug-in class whose services
    /// come from <see cref="EmittedPluginServices"/>.
    /// </summary>
    /// <param name="root">The folder that holds the plug-in folders.</param>
    /// <param name="name">The assembly and folder name.</param>
    /// <param name="identity">The assembly's <see cref="SplicerPluginAttribute"/>, or null for none.</param>
    /// <param name="informationalVersion">The assembly's informational version, or null for none.</param>
    /// <param name="attributes">More assembly attributes.</param>
    /// <returns>The plug-in folder.</returns>
    public static string Emit(string root, string name, CustomAttributeBuilder? identity, string? informationalVersion = null, params CustomAttributeBuilder[] attributes)
    {
        var assembly = new PersistedAssemblyBuilder(new AssemblyName(name) { Version = new Version(1, 2, 3, 0) }, typeof(object).Assembly);
        foreach (var attribute in identity is null ? attributes : [identity, .. attributes])
        {
            assembly.SetCustomAttribute(attribute);
        }

        if (informationalVersion is not null)
        {
            assembly.SetCustomAttribute(new CustomAttributeBuilder(
                typeof(AssemblyInformationalVersionAttribute).GetConstructor([typeof(string)])!,
                [informationalVersion]));
        }

        var type = assembly.DefineDynamicModule(name)
            .DefineType($"{name}.Plugin", TypeAttributes.Public | TypeAttributes.Sealed | TypeAttributes.Class, typeof(object), [typeof(IPlugin)]);
        type.DefineDefaultConstructor(MethodAttributes.Public);
        var configure = type.DefineMethod(
            nameof(IPlugin.ConfigureServices),
            MethodAttributes.Public | MethodAttributes.Virtual | MethodAttributes.Final | MethodAttributes.HideBySig | MethodAttributes.NewSlot,
            typeof(void),
            [typeof(IServiceCollection)]);
        var il = configure.GetILGenerator();
        il.Emit(OpCodes.Ldarg_1);
        il.Emit(OpCodes.Call, typeof(EmittedPluginServices).GetMethod(nameof(EmittedPluginServices.Configure))!);
        il.Emit(OpCodes.Ret);
        type.CreateType();

        var directory = Directory.CreateDirectory(Path.Combine(root, name)).FullName;
        assembly.Save(Path.Combine(directory, name + ".dll"));
        return directory;
    }

    /// <summary>Builds a <see cref="SplicerPluginAttribute"/>.</summary>
    /// <param name="id">The id argument.</param>
    /// <param name="key">The key argument.</param>
    /// <param name="named">Named arguments, by property name.</param>
    /// <returns>The attribute builder.</returns>
    public static CustomAttributeBuilder Identity(string id, string? key, params (string Name, string Value)[] named)
    {
        var type = typeof(SplicerPluginAttribute);
        return new CustomAttributeBuilder(
            type.GetConstructor([typeof(string), typeof(string)])!,
            [id, key],
            named.Select(n => type.GetProperty(n.Name)!).ToArray(),
            named.Select(n => (object)n.Value).ToArray());
    }
}
