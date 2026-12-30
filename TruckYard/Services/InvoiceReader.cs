using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using TruckYard.Models;

namespace TruckYard.Services;

public sealed record InvoiceInfo(string AccessKey, string? Recipient,
    string? Origin = null, string? Destination = null, bool Pickup = false, bool Delivery = false,
    string? Description = null, string? Plate = null, string? Carrier = null, long? Volumes = null,
    decimal? GrossKg = null, decimal? NetKg = null, decimal MinimumKg = 0)
{
    public decimal? WeightKg => GrossKg is decimal gross ? decimal.Ceiling(gross * 100) / 100 : null;
}

public static class InvoiceReader
{
    private static readonly XNamespace Ns = "http://www.portalfiscal.inf.br/nfe";

    public static InvoiceInfo? Read(Stream stream)
    {
        try
        {
            using var reader = XmlReader.Create(stream, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = DocumentService.MaxBytes,
                IgnoreComments = true
            });
            var root = XElement.Load(reader);
            var invoice = root.Name == Ns + "nfeProc" ? Only(root, "NFe") : root;
            if (invoice?.Name != Ns + "NFe") return null;
            var info = Only(invoice, "infNFe");
            if (info == null) return null;
            var id = (string?)info.Attribute("Id");
            if (id?.StartsWith("NFe", StringComparison.Ordinal) != true) return null;
            var key = id[3..];
            var header = info.Element(Ns + "ide");
            if (!InvoiceKey.IsValid(key) || header?.Element(Ns + "mod")?.Value != "55" ||
                header.Element(Ns + "nNF")?.Value.PadLeft(9, '0') != key[25..34] ||
                header.Element(Ns + "serie")?.Value.PadLeft(3, '0') != key[22..25] ||
                header.Element(Ns + "cDV")?.Value != key[43..]) return null;

            var protocolKey = root.Element(Ns + "protNFe")?.Element(Ns + "infProt")?.Element(Ns + "chNFe")?.Value;
            if (protocolKey != null && protocolKey != key) return null;
            var recipient = info.Element(Ns + "dest")?.Element(Ns + "xNome")?.Value.Trim();
            return recipient?.Length > 200 ? null : Details(info, key, recipient);
        }
        catch (XmlException)
        {
            return null;
        }
    }

    private static InvoiceInfo? Details(XElement info, string key, string? recipient)
    {
        var pickup = info.Element(Ns + "retirada");
        var delivery = info.Element(Ns + "entrega");
        var origin = Place(pickup ?? info.Element(Ns + "emit")?.Element(Ns + "enderEmit"));
        var destination = Place(delivery ?? info.Element(Ns + "dest")?.Element(Ns + "enderDest"));
        var products = info.Elements(Ns + "det").Select(d => Text(d.Element(Ns + "prod"), "xProd", 200))
            .OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase);
        var description = string.Join(", ", products);
        var transport = info.Element(Ns + "transp");
        var vehicle = transport?.Element(Ns + "veicTransp");
        var plate = vehicle?.Element(Ns + "placa")?.Value.Trim();
        if (info.Elements(Ns + "transp").Skip(1).Any() ||
            transport?.Elements(Ns + "veicTransp").Skip(1).Any() == true ||
            vehicle?.Elements(Ns + "placa").Skip(1).Any() == true) return null;
        if (string.IsNullOrEmpty(plate)) plate = null;
        else if (LicensePlate.Parse(plate) == null) return null;

        var carrier = Text(transport?.Element(Ns + "transporta"), "xNome", 200);
        decimal? gross = 0, net = 0, count = 0;
        decimal minimum = 0;
        foreach (var volume in transport?.Elements(Ns + "vol") ?? [])
        {
            if (!TryQuantity(volume, "pesoB", out var weight) ||
                !TryQuantity(volume, "pesoL", out var liquid) ||
                !TryQuantity(volume, "qVol", out var units) ||
                units % 1 > 0 || weight < liquid) return null;
            gross += weight;
            net += liquid;
            count += units;
            minimum += weight ?? liquid ?? 0;
        }
        return new InvoiceInfo(key, recipient, origin, destination, pickup != null, delivery != null,
            description.Length is > 0 and <= 200 ? description : null, plate, carrier,
            count > 0 ? (long?)count : null, gross > 0 ? gross : null, net > 0 ? net : null, minimum);
    }

    private static bool TryQuantity(XElement volume, string field, out decimal? quantity)
    {
        quantity = null;
        if (volume.Elements(Ns + field).Skip(1).Any()) return false;
        var text = volume.Element(Ns + field)?.Value.Trim();
        if (string.IsNullOrEmpty(text)) return true;
        if (text.Length > 16 || !decimal.TryParse(text, NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out var value) || value > 999999999999m ||
            decimal.Round(value, 3) != value) return false;
        if (value > 0) quantity = value;
        return true;
    }

    private static string? Place(XElement? address)
    {
        var city = Text(address, "xMun", 110);
        var state = Text(address, "UF", 2);
        return city == null ? null : state == null ? city : $"{city}/{state}";
    }

    private static string? Text(XElement? parent, string field, int limit)
    {
        var value = parent?.Element(Ns + field)?.Value.Trim();
        return !string.IsNullOrEmpty(value) && value.Length <= limit ? value : null;
    }

    private static XElement? Only(XElement parent, string name)
    {
        var matches = parent.Elements(Ns + name).Take(2).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }
}
