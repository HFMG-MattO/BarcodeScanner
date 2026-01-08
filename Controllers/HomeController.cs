using System.Diagnostics;
using BarcodeScanner.Models;
using Microsoft.AspNetCore.Mvc;
using ZXing;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Tesseract;
using ZXing.Common;

namespace BarcodeScanner.Controllers
{
    public class HomeController : Controller
    {
        private readonly MultiFormatReader _barcodeReader;
        private readonly Dictionary<DecodeHintType, object> _hints;

        public HomeController()
        {
            _barcodeReader = new MultiFormatReader();
            _hints = new Dictionary<DecodeHintType, object>
            {
                { DecodeHintType.POSSIBLE_FORMATS, new List<BarcodeFormat> { BarcodeFormat.PDF_417, BarcodeFormat.QR_CODE, BarcodeFormat.CODE_128 } },
                { DecodeHintType.TRY_HARDER, true }
            };
        }

        public IActionResult Index()
        {
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> Scan(IFormFile imageFile)
        {
            if (imageFile == null || imageFile.Length == 0)
            {
                return View("Index", new BarcodeResult { Success = false, ErrorMessage = "No file uploaded." });
            }

            try
            {
                using var stream = imageFile.OpenReadStream();
                using var image = await Image.LoadAsync<Rgba32>(stream);

                // Convert ImageSharp image to byte array for ZXing
                int width = image.Width;
                int height = image.Height;
                Rgba32[] pixelData = new Rgba32[width * height];
                image.CopyPixelDataTo(pixelData);

                byte[] pixels = new byte[width * height * 3]; // RGB
                for (int i = 0; i < pixelData.Length; i++)
                {
                    pixels[i * 3] = pixelData[i].R;
                    pixels[i * 3 + 1] = pixelData[i].G;
                    pixels[i * 3 + 2] = pixelData[i].B;
                }

                var luminanceSource = new RGBLuminanceSource(pixels, width, height);
                var binaryBitmap = new BinaryBitmap(new HybridBinarizer(luminanceSource));
                var barcodeResult = _barcodeReader.decode(binaryBitmap, _hints);

                VehicleLicense? parsedLicense = null;
                if (barcodeResult != null && barcodeResult.BarcodeFormat == BarcodeFormat.PDF_417 && barcodeResult.Text.StartsWith("%"))
                {
                    parsedLicense = ParseVehicleLicense(barcodeResult.Text);
                }

                // OCR
                string ocrText = "";
                try
                {
                    using var memoryStream = new MemoryStream();
                    await imageFile.CopyToAsync(memoryStream);
                    byte[] imageBytes = memoryStream.ToArray();

                    using var engine = new TesseractEngine(@"./tessdata", "eng", EngineMode.Default);
                    using var img = Pix.LoadFromMemory(imageBytes);
                    using var page = engine.Process(img);
                    ocrText = page.GetText();
                }
                catch (Exception ocrEx)
                {
                    ocrText = $"OCR Error: {ocrEx.Message}";
                }

                bool ocrMatches = false;
                if (parsedLicense != null && !string.IsNullOrEmpty(ocrText) && !ocrText.Contains("OCR Error"))
                {
                    ocrMatches = CheckOcrMatch(parsedLicense, ocrText);
                }

                if (barcodeResult != null)
                {
                    return View("Index", new BarcodeResult
                    {
                        Success = true,
                        DecodedText = barcodeResult.Text,
                        Format = barcodeResult.BarcodeFormat.ToString(),
                        OcrText = ocrText,
                        ParsedLicense = parsedLicense,
                        OcrMatchesBarcode = ocrMatches
                    });
                }
                else if (!string.IsNullOrEmpty(ocrText) && !ocrText.Contains("OCR Error"))
                {
                    return View("Index", new BarcodeResult
                    {
                        Success = true,
                        OcrText = ocrText,
                        OcrMatchesBarcode = false,
                        ErrorMessage = "No barcode found, but OCR text extracted."
                    });
                }
                else
                {
                    return View("Index", new BarcodeResult { Success = false, ErrorMessage = "No barcode or readable text found in the image.", OcrText = ocrText });
                }
            }
            catch (Exception ex)
            {
                return View("Index", new BarcodeResult { Success = false, ErrorMessage = $"Error processing image: {ex.Message}" });
            }
        }

        public IActionResult Privacy()
        {
            return View();
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }

        private VehicleLicense? ParseVehicleLicense(string text)
        {
            var parts = text.Split('%');
            if (parts.Length < 15) return null;

            return new VehicleLicense
            {
                Header = parts[1],
                LicenseNumber = parts[6],
                RegistrationNumber = parts[5],
                LicensePlate = parts[7],
                VehicleType = parts[8],
                Make = parts[9],
                Model = parts[10],
                Color = parts[11],
                Vin = parts[12],
                EngineNumber = parts[13],
                ExpiryDate = parts[14].Trim()
            };
        }

        private bool CheckOcrMatch(VehicleLicense license, string ocrText)
        {
            var ocrUpper = ocrText.ToUpperInvariant();
            var matches = 0;
            var totalChecks = 0;

            // Check license plate
            if (!string.IsNullOrEmpty(license.LicensePlate))
            {
                totalChecks++;
                if (ocrUpper.Contains(license.LicensePlate.ToUpperInvariant()))
                    matches++;
            }

            // Check make
            if (!string.IsNullOrEmpty(license.Make))
            {
                totalChecks++;
                if (ocrUpper.Contains(license.Make.ToUpperInvariant()))
                    matches++;
            }

            // Check model
            if (!string.IsNullOrEmpty(license.Model))
            {
                totalChecks++;
                if (ocrUpper.Contains(license.Model.ToUpperInvariant()))
                    matches++;
            }

            // Check registration number
            if (!string.IsNullOrEmpty(license.RegistrationNumber))
            {
                totalChecks++;
                if (ocrUpper.Contains(license.RegistrationNumber.ToUpperInvariant()))
                    matches++;
            }

            // Consider it a match if at least 50% of checked fields match
            return totalChecks > 0 && (double)matches / totalChecks >= 0.5;
        }
    }
}
