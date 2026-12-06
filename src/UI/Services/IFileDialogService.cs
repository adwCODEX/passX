using System.Threading.Tasks;

namespace passX.Services;

public interface IFileDialogService
{
    Task<string?> PickOpenVaultFileAsync();
    Task<string?> PickSaveVaultFileAsync(string suggestedFileName = "vault.passx");
}
