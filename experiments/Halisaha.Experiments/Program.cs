using System.Runtime.InteropServices;
using Halisaha.Experiments;

// Kullanım (repo kökünden):
//   dotnet run -c Release --project experiments/Halisaha.Experiments -- [d1 d2 … | all] [--quick] [--out <klasör>]
// Varsayılan: hepsi, experiments/results'a.
var outIndex = Array.IndexOf(args, "--out");
var output = outIndex >= 0 && outIndex + 1 < args.Length ? args[outIndex + 1] : Path.Combine("experiments", "results");
var quick = args.Contains("--quick");
var names = args.Where((a, i) => !a.StartsWith("--", StringComparison.Ordinal) && !(outIndex >= 0 && i == outIndex + 1)).ToList();
if (names.Count == 0 || names.Contains("all"))
{
    names = [.. Experiments.Names];
}

var unknown = names.Except(Experiments.Names).ToList();
if (unknown.Count > 0)
{
    Console.Error.WriteLine($"Bilinmeyen deney: {string.Join(", ", unknown)}. Seçenekler: {string.Join(" ", Experiments.Names)} all");
    return 1;
}

#if DEBUG
Console.WriteLine("Uyarı: Debug derlemesi. Süreler için -c Release kullanın.");
#endif
Directory.CreateDirectory(output);
File.WriteAllText(Path.Combine(output, "environment.txt"),
    $"date_utc={DateTime.UtcNow:yyyy-MM-ddTHH:mm:ssZ}\nmachine={Environment.MachineName}\nos={RuntimeInformation.OSDescription}\n" +
    $"cpu_count={Environment.ProcessorCount}\nruntime={RuntimeInformation.FrameworkDescription}\nquick={quick}\n");

var experiments = new Experiments(output, quick, Console.Out);
foreach (var name in names)
{
    experiments.Run(name);
}

Console.WriteLine($"CSV'ler: {Path.GetFullPath(output)}");
return 0;
