namespace passX.Core.Vault;

public sealed record KdfParameters(
    int MemorySizeKiB = KdfParameters.DefaultMemorySizeKiB,
    int Iterations = KdfParameters.DefaultIterations,
    int DegreeOfParallelism = KdfParameters.DefaultParallelism)
{
    public const int DefaultMemorySizeKiB = 65_536;
    public const int DefaultIterations = 3;
    public const int DefaultParallelism = 4;

    public const int MinMemorySizeKiB = 8;
    public const int MaxMemorySizeKiB = 1_048_576;
    public const int MinIterations = 1;
    public const int MaxIterations = 100;
    public const int MinParallelism = 1;
    public const int MaxParallelism = 64;

    public static KdfParameters InteractiveDefault { get; } = new();

    public void Validate()
    {
        if (MemorySizeKiB is < MinMemorySizeKiB or > MaxMemorySizeKiB)
        {
            throw new VaultFormatException(
                $"Invalid Argon2id memory size ({MemorySizeKiB} KiB); expected {MinMemorySizeKiB}..{MaxMemorySizeKiB}.");
        }

        if (Iterations is < MinIterations or > MaxIterations)
        {
            throw new VaultFormatException(
                $"Invalid Argon2id iteration count ({Iterations}); expected {MinIterations}..{MaxIterations}.");
        }

        if (DegreeOfParallelism is < MinParallelism or > MaxParallelism)
        {
            throw new VaultFormatException(
                $"Invalid Argon2id parallelism ({DegreeOfParallelism}); expected {MinParallelism}..{MaxParallelism}.");
        }
    }
}
