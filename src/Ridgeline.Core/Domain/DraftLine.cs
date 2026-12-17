namespace Ridgeline.Core.Domain;

public sealed record DraftLine(
    int Line,
    string PartNumber,
    string Description,
    int Quantity,
    string Unit,
    decimal ExtractionConfidence);
