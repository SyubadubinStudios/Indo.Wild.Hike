using IndoWildHike.Tools;

return args switch
{
    ["bake", var region] => WorldCommands.Bake(region),
    ["validate", var region] => WorldCommands.Validate(region),
    ["preview", var region, var output] => WorldCommands.Preview(region, output),
    ["export", var region, var directory] => WorldCommands.Export(region, directory),
    _ => Usage(),
};

static int Usage()
{
    Console.Error.WriteLine("""
        Indo Wild Hike tools

          bake <region>              Generate worlds/<region>/terrain.iwh from region.json
          validate <region>          Check content references, places, trails and asset files
          preview <region> <file>    Write a shaded-relief map (.ppm) of the baked region
          export <region> <folder>   Write the raw buffers the renderer receives, for running it outside the app
        """);
    return 1;
}
