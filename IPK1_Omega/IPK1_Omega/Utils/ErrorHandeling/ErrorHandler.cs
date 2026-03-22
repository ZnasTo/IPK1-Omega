namespace IPK1_Omega.Utils.ErrorHandeling;


public static class ErrorHandler
{
    public static void ExitWithError(string message, ExitCode exitCode)
    {
        Console.Error.WriteLine($"Error: {message}");
        Environment.Exit((int)exitCode);
    }
    
    public static void PrintError(string message)
    {
        Console.Error.WriteLine($"Error: {message}");
    }
}
