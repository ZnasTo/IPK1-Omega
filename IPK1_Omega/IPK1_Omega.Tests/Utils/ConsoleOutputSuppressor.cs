namespace IPK1_Omega.Tests.Utils;

// Temporarily suppresses Console.Out and Console.Error output during test execution.
public sealed class ConsoleOutputSuppressor : IDisposable
{
    private readonly TextWriter _originalOut;
    private readonly TextWriter _originalError;

    public ConsoleOutputSuppressor()
    {
        _originalOut = Console.Out;
        _originalError = Console.Error;
        
        // Redirect to a null writer to suppress output
        Console.SetOut(TextWriter.Null);
        Console.SetError(TextWriter.Null);
    }

    public void Dispose()
    {
        // Restore original output
        Console.SetOut(_originalOut);
        Console.SetError(_originalError);
    }
}

