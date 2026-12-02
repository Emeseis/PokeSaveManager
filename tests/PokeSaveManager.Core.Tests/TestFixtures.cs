namespace PokeSaveManager.Core.Tests;

internal static class TestFixtures
{
    public static string GetTestFilesDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "TestFiles");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException(
            "Não foi possível localizar a pasta 'TestFiles' a partir do diretório de testes.");
    }

    public static string GetFixturePath(string fileName)
    {
        var path = Path.Combine(GetTestFilesDirectory(), fileName);
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"Fixture de teste não encontrada: {path}", path);
        }

        return path;
    }

    public static byte[] ReadFixtureBytes(string fileName) => File.ReadAllBytes(GetFixturePath(fileName));

    /// <summary>
    /// Cria um sufixo DeSmuME (.dsv) válido (122 bytes terminando com "|-DESMUME SAVE-|")
    /// para validar o round-trip de saves NDS no formato DraStic/DeSmuME.
    /// </summary>
    public static byte[] CreateDesmumeDsvBytes(byte[] rawSaveBytes)
    {
        // DeSmuME footer: 106 bytes de metadados + 16 bytes de assinatura "|-DESMUME SAVE-|"
        var footer = new byte[122];
        footer[0] = 0x7C; // '|'
        var magic = "|-DESMUME SAVE-|"u8;
        magic.CopyTo(footer.AsSpan(footer.Length - magic.Length));

        var result = new byte[rawSaveBytes.Length + footer.Length];
        rawSaveBytes.CopyTo(result, 0);
        footer.CopyTo(result, rawSaveBytes.Length);
        return result;
    }
}
