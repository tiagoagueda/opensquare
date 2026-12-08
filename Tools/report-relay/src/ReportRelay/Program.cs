using ReportRelay;

RelayOptions options;
try
{
    options = RelayOptions.FromEnvironment(Environment.GetEnvironmentVariable);
}
catch (Exception e) when (e is InvalidOperationException || e is IOException)
{
    Console.Error.WriteLine("report-relay: " + e.Message);
    return 2;
}

WebApplication app = RelayApp.Build(WebApplication.CreateBuilder(args), options);
app.Run();
return 0;
