using Cratis.Arc;

var builder = WebApplication.CreateBuilder(args);
builder.AddCratis(
    configureChronicleBuilder: chronicleBuilder => chronicleBuilder.WithCamelCaseNamingPolicy(),
    configureArcBuilder: arcBuilder => arcBuilder.WithMongoDB(configureMongoDB: mongoBuilder => mongoBuilder.WithCamelCaseNamingPolicy()));
builder.Services.PostConfigure<ArcOptions>(o => o.GeneratedApis.SegmentsToSkipForRoute = "CratisApp".Split('.').Length);
builder.Services.AddControllers();
var app = builder.Build();
app.UseRouting();
app.UseWebSockets();
app.MapControllers();
app.UseCratis();
await app.RunAsync();
