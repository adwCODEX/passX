namespace passX.Core.Hygiene;

public interface IClipboardService
{
    Task SetTextAsync(string text);
    Task ClearAsync();
}
