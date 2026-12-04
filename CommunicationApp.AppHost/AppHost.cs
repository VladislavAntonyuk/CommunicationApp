var builder = DistributedApplication.CreateBuilder(args);

var broker = builder.AddMosquitto("MessageBroker", port: 1883)
    .WithContainerFiles("/mosquitto/config",
    [
        new ContainerFile
        {
            Name = "mosquitto.conf",
            SourcePath = Path.Combine(builder.AppHostDirectory, "mosquitto", "mosquitto.conf")
        }
    ])
    .WithDataVolume();

var database = builder.AddPostgres("Postgres")
    .WithDataVolume()
    .AddDatabase("CommunicationApiDb");

builder.AddDotnetProject("api", "../CommunicationApi/CommunicationApi.csproj")
    .WithReference(broker)
    .WaitFor(broker)
    .WithReference(database)
    .WaitFor(database);

builder.Build().Run();
