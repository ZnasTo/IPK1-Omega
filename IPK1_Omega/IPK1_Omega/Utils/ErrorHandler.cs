namespace IPK1_Omega.Utils;

// Centralized error handling: use PrintError for non-fatal errors, ExitWithError for fatal ones.

public static class ErrorHandler
{
    public static void ExitWithError(string message, int exitCode = 1)
    {
        Console.Error.WriteLine($"Error: {message}");
        Environment.Exit(exitCode);
    }
    
    public static void PrintError(string message)
    {
        Console.Error.WriteLine($"Error: {message}");
    }
}


