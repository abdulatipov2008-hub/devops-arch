using System.Text.Encodings.Web;
using System.Text.Unicode;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);

builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Encoder =
        JavaScriptEncoder.Create(UnicodeRanges.All));

var connectionString =
    Environment.GetEnvironmentVariable("CONNECTION_STRING")
    ?? throw new InvalidOperationException("No connection string");

builder.Services.AddSingleton(
    NpgsqlDataSource.Create(connectionString));

var app = builder.Build();

var dataSource =
    app.Services.GetRequiredService<NpgsqlDataSource>();

await using (var cmd = dataSource.CreateCommand(
    @"CREATE TABLE IF NOT EXISTS appointments (
        id SERIAL PRIMARY KEY,
        doctor TEXT NOT NULL,
        appointment_time TEXT NOT NULL
    )"))
{
    await cmd.ExecuteNonQueryAsync();
}

app.MapGet("/health", () =>
    Results.Ok(new { status = "ok" }));

app.MapGet("/appointments", async (NpgsqlDataSource db) =>
{
    var list = new List<Appointment>();

    await using var cmd = db.CreateCommand(
        "SELECT id, doctor, appointment_time FROM appointments ORDER BY id");

    await using var reader = await cmd.ExecuteReaderAsync();

    while (await reader.ReadAsync())
    {
        list.Add(new Appointment(
            reader.GetInt32(0),
            reader.GetString(1),
            reader.GetString(2)));
    }

    return Results.Ok(list);
});

app.MapGet("/appointments/{id:int}",
    async (int id, NpgsqlDataSource db) =>
{
    await using var cmd = db.CreateCommand(
        "SELECT id, doctor, appointment_time FROM appointments WHERE id = $1");

    cmd.Parameters.AddWithValue(id);

    await using var reader = await cmd.ExecuteReaderAsync();

    if (!await reader.ReadAsync())
        return Results.NotFound();

    return Results.Ok(new Appointment(
        reader.GetInt32(0),
        reader.GetString(1),
        reader.GetString(2)));
});

app.MapPost("/appointments",
    async (AppointmentInput input, NpgsqlDataSource db) =>
{
    await using var cmd = db.CreateCommand(
        "INSERT INTO appointments (doctor, appointment_time) VALUES ($1, $2) RETURNING id");

    cmd.Parameters.AddWithValue(input.Doctor);
    cmd.Parameters.AddWithValue(input.Time);

    var id = (int)(await cmd.ExecuteScalarAsync())!;

    return Results.Created(
        $"/appointments/{id}",
        new Appointment(id, input.Doctor, input.Time));
});

app.MapPut("/appointments/{id:int}",
    async (int id, AppointmentInput input, NpgsqlDataSource db) =>
{
    await using var cmd = db.CreateCommand(
        "UPDATE appointments SET doctor = $1, appointment_time = $2 WHERE id = $3");

    cmd.Parameters.AddWithValue(input.Doctor);
    cmd.Parameters.AddWithValue(input.Time);
    cmd.Parameters.AddWithValue(id);

    var rows = await cmd.ExecuteNonQueryAsync();

    return rows == 0
        ? Results.NotFound()
        : Results.Ok(new Appointment(
            id, input.Doctor, input.Time));
});

app.MapDelete("/appointments/{id:int}",
    async (int id, NpgsqlDataSource db) =>
{
    await using var cmd = db.CreateCommand(
        "DELETE FROM appointments WHERE id = $1");

    cmd.Parameters.AddWithValue(id);

    var rows = await cmd.ExecuteNonQueryAsync();

    return rows == 0
        ? Results.NotFound()
        : Results.NoContent();
});

app.Run();

record Appointment(int Id, string Doctor, string Time);
record AppointmentInput(string Doctor, string Time);
