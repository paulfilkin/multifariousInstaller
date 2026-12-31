using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace MultifariousInstaller.Setup.Compile;

/// <summary>
/// Sets a program's icon and version details in its resources (TDD 7.1), with Windows' own functions for changing a
/// program's resources.  They write the file again, so this is done before the installer's data is added: anything
/// after the program's image would be lost.
/// </summary>
internal static unsafe class ExeResources
{
    /// <summary>A resource's name: a number, or a text.</summary>
    private readonly record struct ResourceName(ushort Id, string? Text);

    private readonly record struct Resource(int Type, ResourceName Name, ushort Language);

    /// <param name="path">The program.  Nothing else may have it open.</param>
    /// <param name="icon">The pictures of the icon to give it, or null to leave the icon it has.</param>
    /// <param name="version">The version details (<see cref="VersionResource.Build"/>).</param>
    /// <exception cref="Win32Exception">Windows could not read or change the program's resources.</exception>
    public static void Set(string path, IReadOnlyList<IconImage>? icon, byte[] version)
    {
        // What is taken out first: the version details the program has, in whatever languages, and with a new icon
        // every icon it has, so Explorer has one to show and it is the script's.
        var replaced = Existing(path, icon is null ? [Native.RtVersion] : [Native.RtVersion, Native.RtGroupIcon, Native.RtIcon]);

        var update = Native.BeginUpdateResource(path, 0);
        if (update == 0) throw new Win32Exception(Marshal.GetLastPInvokeError());

        try
        {
            foreach (var resource in replaced) Update(update, resource.Type, resource.Name, resource.Language, null);

            if (icon is not null)
            {
                for (var i = 0; i < icon.Count; i++)
                    Update(update, Native.RtIcon, new ResourceName((ushort)(i + 1), null), 0, icon[i].Picture);
                Update(update, Native.RtGroupIcon, new ResourceName(1, null), 0, IconFile.Group(icon, firstId: 1));
            }

            Update(update, Native.RtVersion, new ResourceName(1, null), 0, version);
        }
        catch
        {
            Native.EndUpdateResource(update, 1);
            throw;
        }

        if (Native.EndUpdateResource(update, 0) == 0) throw new Win32Exception(Marshal.GetLastPInvokeError());
    }

    /// <summary>Adds or replaces a resource, or with no data takes it out.</summary>
    private static void Update(nint update, int type, ResourceName name, ushort language, byte[]? data)
    {
        fixed (char* text = name.Text)
        fixed (byte* bytes = data)
        {
            var nameArgument = name.Text is null ? name.Id : (nint)text;
            if (Native.UpdateResource(update, type, nameArgument, language, bytes, (uint)(data?.Length ?? 0)) == 0)
                throw new Win32Exception(Marshal.GetLastPInvokeError());
        }
    }

    /// <summary>The program's resources of these types, in every language.</summary>
    private static List<Resource> Existing(string path, int[] types)
    {
        var module = Native.LoadLibraryEx(path, 0, Native.LoadLibraryAsDatafile | Native.LoadLibraryAsImageResource);
        if (module == 0) throw new Win32Exception(Marshal.GetLastPInvokeError());

        try
        {
            var found = new List<Resource>();
            foreach (var type in types)
            {
                var names = new List<ResourceName>();
                Enumerate(names, handle => Native.EnumResourceNames(module, type, &NameFound, handle));

                foreach (var name in names)
                {
                    var languages = new List<ushort>();
                    fixed (char* text = name.Text)
                    {
                        var nameArgument = name.Text is null ? name.Id : (nint)text;
                        Enumerate(languages, handle => Native.EnumResourceLanguages(module, type, nameArgument, &LanguageFound, handle));
                    }

                    found.AddRange(languages.Select(language => new Resource(type, name, language)));
                }
            }

            return found;
        }
        finally
        {
            // The program must be closed again before its resources can be changed.
            Native.FreeLibrary(module);
        }
    }

    /// <summary>Runs one of Windows' enumerating functions, which calls back for each thing it finds; the list the
    /// call-back adds to is handed through as a handle.</summary>
    private static void Enumerate<T>(List<T> list, Func<nint, int> enumerate)
    {
        var handle = GCHandle.Alloc(list);
        try
        {
            if (enumerate(GCHandle.ToIntPtr(handle)) != 0) return;

            var error = Marshal.GetLastPInvokeError();
            if (error is not (0 or Native.ErrorResourceDataNotFound or Native.ErrorResourceTypeNotFound))
                throw new Win32Exception(error);
        }
        finally
        {
            handle.Free();
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int NameFound(nint module, nint type, nint name, nint parameter)
    {
        // A name below 65536 is a number; anything else points at a text that is only there during this call.
        var names = (List<ResourceName>)GCHandle.FromIntPtr(parameter).Target!;
        names.Add((nuint)name >> 16 == 0 ? new ResourceName((ushort)name, null) : new ResourceName(0, new string((char*)name)));
        return 1;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int LanguageFound(nint module, nint type, nint name, ushort language, nint parameter)
    {
        ((List<ushort>)GCHandle.FromIntPtr(parameter).Target!).Add(language);
        return 1;
    }
}
