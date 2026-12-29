using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using TruckYard.Dtos;
using TruckYard.Models;
using TruckYard.Services;

namespace TruckYard.Tests;

public class InvoiceTests
{
    internal const string Key = "35261212345678000123550010000001231123456780";
    internal const string Xml = """
        <NFe xmlns="http://www.portalfiscal.inf.br/nfe">
          <infNFe Id="NFe35261212345678000123550010000001231123456780" versao="4.00">
            <ide><mod>55</mod><serie>1</serie><nNF>123</nNF><cDV>0</cDV></ide>
            <dest><xNome>Loja de teste</xNome></dest>
          </infNFe>
        </NFe>
        """;

    private static InvoiceInfo? Read(string xml)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        return InvoiceReader.Read(stream);
    }

    [Fact]
    public void AcceptsStandaloneAndProcessedInvoiceWithMatchingProtocol()
    {
        var invoice = new InvoiceInfo(Key, "Loja de teste");
        Assert.Equal(invoice, Read(Xml));
        var processed = $"""
            <nfeProc xmlns="http://www.portalfiscal.inf.br/nfe">{Xml}
            <protNFe><infProt><chNFe>{Key}</chNFe></infProt></protNFe></nfeProc>
            """;
        Assert.Equal(invoice, Read(processed));
        Assert.Null(Read(processed.Replace($"<chNFe>{Key}", "<chNFe>999")));
    }

    [Fact]
    public void RejectsInvalidKeysMismatchedNumbersAndMalformedDocuments()
    {
        Assert.False(InvoiceKey.IsValid(null));
        Assert.False(InvoiceKey.IsValid(Key[..43] + "9"));
        Assert.False(InvoiceKey.IsValid(Key.Replace("55", "65")));
        Assert.Null(Read(Xml.Replace(">123<", ">124<")));
        Assert.Null(Read(Xml.Replace("NFe" + Key, "NFe00")));
        Assert.Null(Read("<NFe>"));
        Assert.Null(Read("<!DOCTYPE NFe>" + Xml));
        Assert.Null(Read("<outra/>"));
    }
}

public class DeliveryRuleTests
{
    [Theory]
    [InlineData("Delivered", 10, null, true)]
    [InlineData("Delivered", 9, null, false)]
    [InlineData("Partial", 3, "Recusa parcial", true)]
    [InlineData("Partial", 10, "Excesso", false)]
    [InlineData("Partial", 11, "Excesso", false)]
    [InlineData("Partial", 0, "Recusa total", false)]
    [InlineData("Partial", -2, "Inválido", false)]
    [InlineData("Refused", 0, "Endereço incorreto", true)]
    [InlineData("Refused", 0, " ", false)]
    [InlineData("Returned", 0, "Avaria", true)]
    [InlineData("Returned", 1, "Avaria", false)]
    [InlineData("Other", 0, "Outro", false)]
    public void DeliveredAndReturnedWeightsAlwaysBalance(string outcome, int kg, string? reason, bool accepted)
    {
        var cargo = new Cargo { WeightKg = 10 };
        var error = cargo.RecordDelivery(outcome, kg, reason, DateTime.UtcNow);
        Assert.Equal(accepted, error == null);
        var result = CargoDto.From(cargo);
        if (accepted)
        {
            Assert.Equal(10m, result.DeliveredKg + result.ReturnedKg);
            Assert.True(result.ReturnedKg >= 0);
            Assert.NotNull(result.RecordedAt);
        }
        else Assert.Null(result.Outcome);
    }
}

public class DeliveryApiTests : ApiTest
{
    private async Task<CargoDto> Load(Trip trip, string city)
    {
        var body = new { operationId = Guid.NewGuid(), truckId = trip.TruckId, expectedTripId = trip.Id,
            destination = city, lot = city, description = "Caixas", weightKg = 20 };
        using var result = await client.PostAsJsonAsync("/api/cargo", body);
        return (await result.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<CargoDto>())!;
    }

    private async Task<HttpResponseMessage> Attach(Trip trip, int cargo, string xml, string? key = null)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(xml), "file", "nota.xml");
        form.Add(new StringContent(cargo.ToString()), "cargoId");
        if (key != null) form.Add(new StringContent(key), "accessKey");
        return await client.PostAsync($"/api/nfe/upload/{trip.TruckId}?expectedTripId={trip.Id}&operationId={Guid.NewGuid()}", form);
    }

    [Fact]
    public async Task DifferentFilesWithSameFiscalKeyCannotCrossTrucks()
    {
        var a = await PlanTrip(await RegisterVehicle("AAA1234"), "Itu");
        var b = await PlanTrip(await RegisterVehicle("BBB1234"), "Santos");
        var cargo = await Load(a, "Itu");
        var other = await Load(b, "Santos");
        Assert.Equal(HttpStatusCode.Conflict, (await Attach(a, other.Id, InvoiceTests.Xml)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Attach(a, cargo.Id, "<bad/>")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Attach(a, cargo.Id, InvoiceTests.Xml, "invalid")).StatusCode);
        var result = await Attach(a, cargo.Id, InvoiceTests.Xml);
        var note = await result.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<NfeDto>();
        Assert.Equal(InvoiceTests.Key, note!.AccessKey);
        Assert.Equal(cargo.Id, note.CargoId);
        Assert.Equal("Loja de teste", note.Recipient);
        Assert.Equal(HttpStatusCode.Conflict, (await Attach(b, other.Id, InvoiceTests.Xml + " ")).StatusCode);
        Assert.Single(Directory.GetFiles(Path.Combine(root.FullName, "uploads")));
    }

    [Fact]
    public async Task MultipleStopsKeepIndependentOutcomesAndCannotBeOverwritten()
    {
        var truckId = await RegisterVehicle("AAA1234", await AddDriver());
        var trip = await PlanTrip(truckId, "Santos");
        var a = await Load(trip, "Guarujá");
        var b = await Load(trip, "Santos");
        var url = $"/api/cargo/{a.Id}/delivery";
        var body = new DeliveryRequest(truckId, trip.Id, "Partial", 15, "Cinco kg recusados");
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync(url, body)).StatusCode);
        var movement = new { truckId, expectedTripId = trip.Id };
        (await client.PostAsJsonAsync("/api/movements/exit", await MovementCommand(truckId, movement))).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync(url, body with { TripId = 0 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync(url, body with { DeliveredKg = 25 })).StatusCode);
        var results = await Task.WhenAll(client.PutAsJsonAsync(url, body), client.PutAsJsonAsync(url, body));
        Assert.All(results, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync(url, body with { DeliveredKg = 18 })).StatusCode);
        (await client.PostAsJsonAsync("/api/movements/entry", await MovementCommand(truckId, movement))).EnsureSuccessStatusCode();
        var refusal = new DeliveryRequest(truckId, trip.Id, "Refused", 0, "Cliente fechado");
        (await client.PutAsJsonAsync($"/api/cargo/{b.Id}/delivery", refusal)).EnsureSuccessStatusCode();
        var loads = (await client.GetFromJsonAsync<CargoDto[]>($"/api/cargo/truck/{truckId}"))!;
        Assert.Equal(5, loads.Single(c => c.Destination == "Guarujá").ReturnedKg);
        Assert.Equal(20, loads.Single(c => c.Destination == "Santos").ReturnedKg);
        var audit = await client.GetFromJsonAsync<JsonElement>($"/api/admin/audit?tripId={trip.Id}");
        Assert.Equal(2, audit.GetProperty("items").EnumerateArray().Count(row =>
            row.GetProperty("action").GetString() == "Entrega registrada"));
    }
}
