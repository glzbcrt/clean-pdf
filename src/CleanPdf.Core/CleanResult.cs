namespace CleanPdf.Core;

// OutputPath is null when no removable annotations were found and no copy was saved.
public sealed record CleanResult(string InputPath, string? OutputPath, int PageCount, int RemovedCount);

public sealed class PdfCleaningException(string message, Exception? innerException = null)
    : Exception(message, innerException);
