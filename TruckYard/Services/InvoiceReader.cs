using System.Xml;
using System.Xml.Linq;
using TruckYard.Models;

namespace TruckYard.Services;

public sealed record InvoiceInfo(string AccessKey, string? Recipient);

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
            var id = (string?)info?.Attribute("Id");
            if (id?.StartsWith("NFe", StringComparison.Ordinal) != true) return null;
            var key = id[3..];
            var header = info?.Element(Ns + "ide");
            if (!InvoiceKey.IsValid(key) || header?.Element(Ns + "mod")?.Value != "55" ||
                header.Element(Ns + "nNF")?.Value.PadLeft(9, '0') != key[25..34] ||
                header.Element(Ns + "serie")?.Value.PadLeft(3, '0') != key[22..25] ||
                header.Element(Ns + "cDV")?.Value != key[43..]) return null;

            var protocolKey = root.Element(Ns + "protNFe")?.Element(Ns + "infProt")?.Element(Ns + "chNFe")?.Value;
            if (protocolKey != null && protocolKey != key) return null;
            var recipient = info?.Element(Ns + "dest")?.Element(Ns + "xNome")?.Value.Trim();
            return recipient?.Length > 200 ? null : new InvoiceInfo(key, recipient);
        }
        catch (XmlException)
        {
            return null;
        }
    }

    private static XElement? Only(XElement parent, string name)
    {
        var matches = parent.Elements(Ns + name).Take(2).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }
}
