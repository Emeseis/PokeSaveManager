using System.Runtime.CompilerServices;
using PokeSaveManager.Core.Saves;

namespace PokeSaveManager.Android.Infrastructure;

internal static class SaveSourceSetup
{
    // Must precede startup recovery of trades, Bank withdrawals and drafts.
    #pragma warning disable CA2255 // Android app entry assembly, including restored activities.
    [ModuleInitializer]
    #pragma warning restore CA2255
    internal static void Initialize() => SaveSource.ConfigureNanoReader(DirectSaveReader.ReadAllBytes);
}
