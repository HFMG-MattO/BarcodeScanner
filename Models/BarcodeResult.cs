namespace BarcodeScanner.Models
{
    public class BarcodeResult
    {
        public string? DecodedText { get; set; }
        public string? Format { get; set; }
        public string? OcrText { get; set; }
        public VehicleLicense? ParsedLicense { get; set; }
        public bool OcrMatchesBarcode { get; set; }
        public bool Success { get; set; }
        public string? ErrorMessage { get; set; }
    }
}