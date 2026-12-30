using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using TruckYard.Dtos;
using TruckYard.Models;
using TruckYard.Security;
using TruckYard.Services;
using static TruckYard.Tests.InvoiceTests;

namespace TruckYard.Tests;

public class InvoiceImportTests : ApiTest
{
    private static readonly string Other = Xml.Replace(Key, "35261212345678000123550010000001241123456788")
        .Replace(">123<", ">124<").Replace(">0<", ">8<");
    private static readonly string Complete = Xml.Replace("</dest>", """
        <enderDest><xMun>Itu</xMun><UF>SP</UF></enderDest></dest>
        <emit><enderEmit><xMun>São Paulo</xMun><UF>SP</UF></enderEmit></emit>
        <retirada><xMun>Jundiaí</xMun><UF>SP</UF></retirada>
        <entrega><xMun>Santos</xMun><UF>SP</UF></entrega>
        <det><prod><xProd>Telhas</xProd></prod></det><det><prod><xProd>Blocos</xProd></prod></det>
        <transp><veicTransp><placa>ABC1234</placa></veicTransp><transporta><xNome>Transportes</xNome></transporta>
        <vol><pesoB>5.001</pesoB><pesoL>5</pesoL><qVol>2</qVol></vol>
        <vol><pesoB>3</pesoB><pesoL>2</pesoL><qVol>1</qVol></vol></transp>
        """);

    private static InvoiceInfo? Parse(string xml)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        return InvoiceReader.Read(stream);
    }

    [Fact]
    public void PrefersPhysicalLocationsAndRoundsUpOnlyAfterAddingVolumes()
    {
        var info = Parse(Complete)!;
        Assert.Equal("Jundiaí/SP", info.Origin);
        Assert.Equal("Santos/SP", info.Destination);
        Assert.True(info.Pickup && info.Delivery);
        Assert.Equal("Telhas, Blocos", info.Description);
        Assert.Equal("Transportes", info.Carrier);
        Assert.Equal(3L, info.Volumes);
        Assert.Equal(8.001m, info.GrossKg);
        Assert.Equal(8.01m, info.WeightKg);
        Assert.Equal(7m, info.NetKg);
        var partial = Parse(Complete.Replace("retirada", "outro").Replace("entrega", "outro")
            .Replace("<pesoB>3</pesoB>", "").Replace("<qVol>2</qVol>", ""))!;
        Assert.Equal("São Paulo/SP", partial.Origin);
        Assert.Equal("Itu/SP", partial.Destination);
        Assert.False(partial.Pickup || partial.Delivery);
        Assert.Null(partial.WeightKg);
        Assert.Null(partial.Volumes);
        Assert.Equal(7.001m, partial.MinimumKg);
    }

    [Fact]
    public void AmbiguousTransportCannotHideASecondPlateOrWeight()
    {
        Assert.Null(Parse(Complete.Replace("<transp>", "<transp/><transp>")));
        Assert.Null(Parse(Complete.Replace("<placa>", "<placa>DEF1234</placa><placa>")));
        Assert.Null(Parse(Complete.Replace("<pesoB>", "<pesoB/><pesoB>")));
        Assert.Null(Parse(Complete.Replace("ABC1234", "???")));
    }

    [Theory]
    [InlineData("-2")]
    [InlineData("2,1")]
    [InlineData("4")]
    [InlineData("5.0001")]
    [InlineData("10000000000000000000000000000")]
    public void InvalidOrInconsistentGrossWeightCannotBypassReview(string weight) =>
        Assert.Null(Parse(Complete.Replace("5.001", weight)));

    private async Task<HttpResponseMessage> Send(string[] files, object? request = null, HttpClient? user = null)
    {
        using var data = new MultipartFormDataContent();
        for (var i = 0; i < files.Length; i++)
            data.Add(new ByteArrayContent(Encoding.UTF8.GetBytes(files[i])), "files", $"nota{i}.xml");
        if (request != null)
            data.Add(new StringContent(request as string ?? JsonSerializer.Serialize(request, JsonSerializerOptions.Web)), "request");
        return await (user ?? client).PostAsync("/api/nfe/" + (request == null ? "preview" : "import"), data);
    }

    private async Task<ImportRequest> Review(int id, params string[] files)
    {
        using var response = await Send(files);
        var preview = (await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<ImportPreview>())!;
        var truck = preview.Trucks.Single(t => t.Id == id);
        var rows = preview.Files.Select(f => new InvoiceRow(f.Hash, f.Invoice.Description ?? "Manual",
            f.Invoice.Destination ?? "Itu", f.Invoice.WeightKg ?? 10)).ToArray();
        return new ImportRequest(Guid.NewGuid(), id, truck.Version, truck.Trip?.Id ?? 0, truck.Trip?.Version,
            truck.Trip?.Origin ?? "Jundiaí/SP", truck.Trip?.Destination ?? "Santos/SP", rows);
    }

    [Fact]
    public async Task BatchCreatesOneTripAndSeparateDeliveriesOnlyOnce()
    {
        var id = await RegisterVehicle("ABC-1234", capacityKg: 18.01m);
        string[] files = [Complete, Other];
        var request = await Review(id, files);
        Assert.Empty((await client.GetFromJsonAsync<Trip[]>($"/api/trucks/{id}/trips"))!);
        var responses = await Task.WhenAll(Send(files, request), Send(files, request));
        foreach (var response in responses) response.EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await Send(files, request with { Destination = "Outra" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(files, request with { OperationId = Guid.NewGuid() })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Send([Xml])).StatusCode);
        var trip = Assert.Single((await client.GetFromJsonAsync<Trip[]>($"/api/trucks/{id}/trips"))!);
        var loads = (await client.GetFromJsonAsync<CargoDto[]>($"/api/cargo/truck/{id}"))!;
        var notes = (await client.GetFromJsonAsync<Nfe[]>($"/api/nfe/truck/{id}"))!;
        Assert.Equal(2, notes.Length);
        Assert.Equal(2, loads.Length);
        Assert.Equal(18.01m, loads.Sum(c => c.WeightKg));
        Assert.Contains(loads, c => c.Destination == "Itu" && c.Description == "Manual");
        Assert.Contains(loads, c => c.Destination == "Santos/SP" && c.Description == "Telhas, Blocos");
        Assert.All(notes, n => Assert.Contains(loads, c => c.Id == n.CargoId && c.TripId == trip.Id && c.Lot == "NF-" + n.AccessKey));
        var first = notes.Single(n => n.AccessKey == Key);
        Assert.Equal(8.001m, first.GrossKg);
        Assert.Equal(Complete, await client.GetStringAsync("/api/nfe/download/" + first.Id));
        Assert.Equal(2, Directory.GetFiles(Path.Combine(root.FullName, "uploads")).Length);
    }

    [Fact]
    public async Task SecondLoadOverCapacityRollsBackTripLoadsAndAttachments()
    {
        var id = await RegisterVehicle("ABC1234", capacityKg: 18);
        string[] files = [Complete, Other];
        var request = await Review(id, files);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(files, request)).StatusCode);
        Assert.Empty((await client.GetFromJsonAsync<Trip[]>($"/api/trucks/{id}/trips"))!);
        Assert.Empty((await client.GetFromJsonAsync<CargoDto[]>($"/api/cargo/truck/{id}"))!);
        Assert.Empty((await client.GetFromJsonAsync<Nfe[]>($"/api/nfe/truck/{id}"))!);
        Assert.Empty(Directory.GetFiles(Path.Combine(root.FullName, "uploads")));
        request.Rows[1] = request.Rows[1] with { WeightKg = 9.99m };
        (await Send(files, request)).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task LoadAddedAfterPreviewReducesAvailableCapacity()
    {
        var id = await RegisterVehicle("ABC1234", capacityKg: 20);
        var request = await Review(id, Xml);
        var command = new { truckId = id, operationId = Guid.NewGuid(), expectedTripId = 0,
            description = "Pallet", weightKg = 11 };
        (await client.PostAsJsonAsync("/api/cargo", command)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await Send([Xml], request)).StatusCode);
        using var result = await Send([Xml]);
        var preview = (await result.Content.ReadFromJsonAsync<ImportPreview>())!;
        Assert.Equal(9m, Assert.Single(preview.Trucks).AvailableKg);
        Assert.Empty((await client.GetFromJsonAsync<Trip[]>($"/api/trucks/{id}/trips"))!);
    }

    [Fact]
    public async Task ExistingPlanMustBeExplicitAndCurrent()
    {
        var id = await RegisterVehicle("ABC1234");
        var before = await Review(id, Xml);
        var trip = await PlanTrip(id, "Itu");
        Assert.Equal(HttpStatusCode.Conflict, (await Send([Xml], before)).StatusCode);
        var request = await Review(id, Xml);
        Assert.Equal(trip.Id, request.ExpectedTripId);
        Assert.Equal(HttpStatusCode.Conflict, (await Send([Xml], request with { ExpectedTripVersion = Guid.NewGuid() })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Send([Xml], request with { Destination = "Outro" })).StatusCode);
        (await Send([Xml], request)).EnsureSuccessStatusCode();
        Assert.Equal(trip.Id, Assert.Single((await client.GetFromJsonAsync<Trip[]>($"/api/trucks/{id}/trips"))!).Id);
    }

    [Fact]
    public async Task RejectsTamperingAndInvalidInput()
    {
        var id = await RegisterVehicle("ABC1234");
        var request = await Review(id, Complete);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send([Complete], "{")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send([Complete], new { })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send([Complete], request with { Origin = "" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Send([Xml], request)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send([Complete], request with { TruckId = 999 })).StatusCode);
        var row = request.Rows[0];
        request.Rows[0] = row with { WeightKg = 8 };
        Assert.Equal(HttpStatusCode.BadRequest, (await Send([Complete], request)).StatusCode);
        request.Rows[0] = row with { Destination = " " };
        Assert.Equal(HttpStatusCode.BadRequest, (await Send([Complete], request)).StatusCode);
        var wrong = await Review(await RegisterVehicle("AAA1234"), Complete);
        Assert.Equal(HttpStatusCode.Conflict, (await Send([Complete], wrong)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(["<bad/>"])).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(Enumerable.Repeat(Xml, 11).ToArray())).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Send([Xml, Complete])).StatusCode);
        using var viewer = await Login(Roles.Manager);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send([Xml], user: viewer)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send([Xml], request, viewer)).StatusCode);
    }
}
