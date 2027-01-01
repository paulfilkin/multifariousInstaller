using System.Buffers.Binary;
using MultifariousInstaller.Setup.Compile;

namespace MultifariousInstaller.Tests;

/// <summary>
/// The project's icon (TDD 8.1): the file the application has as its exe's icon and the setup engine as the icon of an
/// installer whose script names none.  The build copies it beside the tests, which read it with the compiler's own
/// reader of an icon file.
/// </summary>
public class IconTests
{
    /// <summary>The sizes Windows asks an icon for, from a title bar at 100 % to Explorer's largest view.</summary>
    public static readonly int[] Sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256];

    /// <summary>The icon's pictures, as the compiler reads an icon file.</summary>
    internal static IReadOnlyList<IconImage> Pictures()
    {
        var pictures = IconFile.Read(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Icon", "multifariousInstaller.ico")));
        Assert.NotNull(pictures);
        return pictures;
    }

    [Fact]
    public void TheIcon_HasASquarePictureAtEachSize_From16To256()
    {
        var pictures = Pictures();

        // A picture's description starts with its width and height, a byte each, where 0 stands for 256.
        Assert.Equal(Sizes, pictures.Select(picture => picture.Description[0] == 0 ? 256 : picture.Description[0]));
        Assert.Equal(Sizes, pictures.Select(picture => picture.Description[1] == 0 ? 256 : picture.Description[1]));

        // Each is a PNG with 32 bits a pixel, whose own heading gives the same size.
        Assert.All(pictures, picture => Assert.Equal(32, BinaryPrimitives.ReadUInt16LittleEndian(picture.Description.AsSpan(6))));
        Assert.All(pictures, picture => Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, picture.Picture[..8]));
        Assert.Equal(Sizes, pictures.Select(picture => (int)BinaryPrimitives.ReadUInt32BigEndian(picture.Picture.AsSpan(16))));
        Assert.Equal(Sizes, pictures.Select(picture => (int)BinaryPrimitives.ReadUInt32BigEndian(picture.Picture.AsSpan(20))));
    }
}
