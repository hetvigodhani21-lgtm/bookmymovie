using System.Security.Cryptography;
using System.Text;
using BookMyMovie.Web.Options;
using Microsoft.Extensions.Options;
using QRCoder;

namespace BookMyMovie.Web.Services;

/// <summary>
/// E-ticket QR codes. The code carries "BMM|{reference}|{signature}", where the signature is a truncated
/// HMAC of the reference, so the gate can tell a genuine ticket from a hand-made one.
/// </summary>
public sealed class TicketService(IOptions<TicketOptions> options)
{
    private const string Prefix = "BMM|";
    private const int SignatureLength = 16;

    public string CreatePayload(string reference) => $"{Prefix}{reference}|{Sign(reference)}";

    public byte[] CreateQrPng(string reference) =>
        PngByteQRCodeHelper.GetQRCode(CreatePayload(reference), QRCodeGenerator.ECCLevel.Q, 10);

    public string CreateQrDataUri(string reference) =>
        "data:image/png;base64," + Convert.ToBase64String(CreateQrPng(reference));

    /// <summary>
    /// Accepts either a scanned QR payload or a typed booking reference.
    /// <paramref name="signatureValid"/> is null when only a reference was given.
    /// </summary>
    public bool TryParse(string input, out string reference, out bool? signatureValid)
    {
        input = input.Trim();
        reference = string.Empty;
        signatureValid = null;

        if (input.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
        {
            var parts = input.Split('|');
            if (parts.Length != 3 || parts[1].Length == 0)
            {
                return false;
            }

            reference = parts[1].ToUpperInvariant();
            var expected = Encoding.ASCII.GetBytes(Sign(reference));
            var actual = Encoding.ASCII.GetBytes(parts[2].ToUpperInvariant());
            signatureValid = CryptographicOperations.FixedTimeEquals(expected, actual);
            return true;
        }

        if (input.Length is < 4 or > 12)
        {
            return false;
        }

        reference = input.ToUpperInvariant();
        return true;
    }

    private string Sign(string reference)
    {
        var key = Encoding.UTF8.GetBytes(options.Value.SigningKey);
        var hash = HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(reference));
        return Convert.ToHexString(hash)[..SignatureLength];
    }
}
