namespace IPK1_Omega.Scanners;

public interface IScanner
{
    Task ScanAsync(CancellationToken cancellationToken = default);
}