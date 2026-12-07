using GPSR.Core;
using GPSR.Core.Operators;
using GPSR.Data;
using GPSR.Utils;
using System.Diagnostics;
using System.Globalization;
using VIN.Core;
using VinEvaluation = VIN.Core.Evaluation;

namespace VIN.Demo {
  /// <summary>
  /// Concept drift detection with variable interaction networks (VINs) on the Resinet data set (hourly PV, consumption
  /// and battery data of four households, 2018):
  ///  1. Sort the data by time and split it into a reference period (Jan–Aug) and a held-back period (Sep–Dec).
  ///  2. Train one GPSR model per target variable (pvProduction, powerConsumption, batterySOC) on the reference period.
  ///  3. VIN A: impacts of the inputs (PFI and SHAP) of these models, evaluated on the reference period.
  ///  4. VIN B: the same, already trained models, with impacts evaluated on the held-back period.
  ///  5. Compare A and B (Spearman, NDCG, scaled cosine, Jaccard, Gini), compute the difference graph and its hotpath.
  ///
  /// Usage: dotnet run -- [reduced|basic] [generations] [populationSize] [trainingRows]
  /// </summary>
  public class Program {
    public static void Main(string[] args) {
      // the sample data uses '.' as decimal separator; GPSR's reader parses with the current culture
      CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
      CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

      var variableSet = args.Length > 0 ? args[0] : "reduced";
      var generations = args.Length > 1 ? int.Parse(args[1]) : 100;
      var populationSize = args.Length > 2 ? int.Parse(args[2]) : 100;
      var trainingRows = args.Length > 3 ? int.Parse(args[3]) : 2000;
      const int seed = 42;
      var splitDate = new DateTime(2018, 9, 1);
      var setName = variableSet.Equals("basic", StringComparison.OrdinalIgnoreCase) ? "BasicVariableSet" : "ReducedVariableSet";

      var targets = new Dictionary<string, List<string>> {
        [Resinet_TargetVariable_PvProduction] = InputVariables[$"Resinet_{setName}_PvProduction"],
        [Resinet_TargetVariable_PowerConsumption] = InputVariables[$"Resinet_{setName}_PowerConsumption"],
        [Resinet_TargetVariable_BatterySOC] = InputVariables[$"Resinet_{setName}_BatterySOC"],
      };

      // --- 1. load, sort by time and split
      var variables = targets.Keys.Concat(targets.Values.SelectMany(v => v)).Distinct().ToList();
      var (reference, holdout) = LoadAndSplit(Path.Combine(AppContext.BaseDirectory, Datasets["Resinet"]), variables, splitDate, seed);
      Console.WriteLine($"Resinet ({setName}): {reference.RowCount} reference rows (< {splitDate:yyyy-MM-dd}), {holdout.RowCount} held-back rows");
      Console.WriteLine($"GPSR: {generations} generations, population {populationSize}, {trainingRows} training rows per model");
      Console.WriteLine();

      // --- 2. train base models on (a sample of) the reference period
      var trainingSet = reference.Shuffle(new FastRandom(seed)).Subset(0, Math.Min(trainingRows, reference.RowCount));
      var models = new List<TargetModel>();
      foreach (var (target, inputs) in targets) {
        var sw = Stopwatch.StartNew();
        var model = TrainModel(target, inputs, trainingSet, reference, generations, populationSize, seed);
        sw.Stop();
        models.Add(model);
        Console.WriteLine($"Model {target} ({sw.Elapsed.TotalSeconds:F1}s)");
        Console.WriteLine($"  f = {model.Model.BestProgram}");
        Console.WriteLine($"  R² training (GPSR) = {1.0 - model.Model.BestProgramNMSE:F4}, R² training (Predict) = {Extraction.ComputeR2(model.Model, trainingSet, model.Task):F4}");
        Console.WriteLine($"  R² reference = {Extraction.ComputeR2(model.Model, reference, model.Task):F4}, " +
                          $"R² held-back = {Extraction.ComputeR2(model.Model, holdout, model.Task):F4}");
      }
      Console.WriteLine();

      // --- 3.-5. build, compare and diff VINs per impact method
      var outDir = Path.Combine(Directory.GetCurrentDirectory(), "vin-output");
      Directory.CreateDirectory(outDir);

      foreach (var method in new[] { ImpactMethod.PFI, ImpactMethod.SHAP }) {
        Console.WriteLine(new string('=', 72));
        Console.WriteLine($"Impact method: {method}");
        Console.WriteLine(new string('=', 72));

        var vinA = VinFactory.Create($"VIN_A_{method}", models, reference, method);
        var vinB = VinFactory.Create($"VIN_B_{method}", models, holdout, method);
        Console.WriteLine(vinA);
        Console.WriteLine(vinB);

        Console.WriteLine("Similarity of VIN A (reference) and VIN B (held-back), 1 = identical:");
        foreach (var (name, value) in VinEvaluation.CompareGraphs(vinA, vinB)) {
          Console.WriteLine($"  {name,-14} {value:F4}");
        }
        Console.WriteLine($"  (Gini coefficient A = {VinEvaluation.Gini(vinA):F4}, B = {VinEvaluation.Gini(vinB):F4})");
        Console.WriteLine();

        var diff = (Graph)VinEvaluation.ComputeDifferenceGraph(vinA, vinB);
        Console.WriteLine("Largest interaction changes |w_A - w_B|:");
        foreach (var e in diff.Edges.OrderByDescending(e => e.Weight).Take(5)) {
          Console.WriteLine($"  {e.Source.Label,-28} -> {e.Target.Label,-18} {e.Weight:F4}");
        }
        var hotpath = (Graph)VinEvaluation.ComputeDifferenceHotpath(vinA, vinB);
        Console.WriteLine($"Hotpath: {string.Join("  ", hotpath.Edges.Select(e => e.ToString()))}");
        Console.WriteLine();

        foreach (var g in new[] { vinA, vinB, diff, hotpath }) {
          File.WriteAllText(Path.Combine(outDir, $"{Sanitize(g.Name)}.dot"), g.ToDot());
        }
      }
      Console.WriteLine($"Graphviz files written to {outDir}");
    }

    private static TargetModel TrainModel(string target, List<string> inputs, DataSet trainingSet, DataSet limitsSet,
                                          int generations, int populationSize, int seed) {
      var task = new GPSR.Core.Task(
        name: $"VIN_{target}",
        inputVariables: inputs,
        optimizationTargets: new HashSet<string> { target },
        metric: EvaluationMetric.NMSE,
        optimizationDirection: OptimizationDirection.Minimize);
      task.VariableLimitsDict = limitsSet.GetDoubleSetLimits();

      var alg = new Algorithm(randomNumberGenerator: new FastRandom(seed),
        generations: generations,
        populationSize: populationSize,
        symbolCount: 25,
        nestingDepth: 8,
        crossoverRate: 0.9,
        mutationRate: 0.25,
        elites: 1);
      alg.SelectedNonterminals = [
        Functions.Addition,
        Functions.Subtraction,
        Functions.Multiplication,
        Functions.AnalyticQuotient,
        Functions.ProtectedLogarithm,
        Functions.ProtectedExponential,
        Functions.Sine,
        Functions.Cosine,
        Functions.HyperbolicTangent
      ];
      alg.SelectedTerminals = [Terminal.Variable, Terminal.Constant];
      alg.Breed = Creation.BreedConstrained;
      alg.Select = Selection.TournamentSelection;
      alg.Optimizer = Optimization.OptimizeCoefficientsAndConstants;
      alg.Crossover = Crossing.Cross;
      alg.Mutators = [Mutation.MutateReplaceSubtree, Mutation.MutateTerminateSubtree];
      alg.Evaluate = GPSR.Core.Operators.Evaluation.EvaluateProgram;
      alg.UseParallelization = true;
      alg.UseDeterministicParallelization = true;
      alg.DeterministicSeed = seed;
      alg.OptimizationIterations = 10;
      alg.LogStatistics = false;

      alg.Fit(task, trainingSet, CancellationToken.None).Wait();
      alg.ComputeScores();
      return new TargetModel(task, alg);
    }

    /// <summary>Reads the given numeric variables, orders all rows by timestamp and splits them at <paramref name="split"/>.</summary>
    private static (DataSet Before, DataSet After) LoadAndSplit(string path, List<string> variables, DateTime split, int seed) {
      var vardict = variables.ToDictionary(v => v, _ => Tuple.Create(SupportedSeriesTypes.Double, ""));
      vardict["timestamp"] = Tuple.Create(SupportedSeriesTypes.DateTime, "dd.MM.yyyy HH:mm");
      var ds = ProtoDataReader.ReadDataset(new FastRandom(seed), path, vardict);

      var time = ds.GetDateTimeSeries("timestamp").Values;
      var order = Enumerable.Range(0, time.Count).OrderBy(i => time[i]).ToList();

      DataSet Select(IEnumerable<int> rows) {
        var idx = rows.ToList();
        var result = new DataSet { Name = ds.Name };
        foreach (var v in variables) {
          var values = ds.GetDoubleSeries(v).Values;
          result.Series[v] = new Series<double> { Name = v, Values = idx.Select(i => values[i]).ToList() };
        }
        return result;
      }
      return (Select(order.Where(i => time[i] < split)), Select(order.Where(i => time[i] >= split)));
    }

    private static string Sanitize(string s) => string.Concat(s.Select(c => char.IsLetterOrDigit(c) || c == '_' ? c : '_'));


    public static Dictionary<string, string> Datasets = new Dictionary<string, string>()
    {
       { "Resinet", Path.Combine("sample-data", "resinet.csv") }
    };

    // note: the radiation sums of the data set are named globalRadiationSum7to12h / globalRadiationSum13to24h
    public static Dictionary<string, List<string>> InputVariables = new Dictionary<string, List<string>>()
    {
       { "Resinet_BasicVariableSet_PvProduction", new List<string>() { "globalRadiation", "globalRadiationSum1h", "relativeHumidity", "airTemperature", "oneHourPrecipitationSum", "age", "dayLength", "hoursAfterSunrise" } }
      ,{ "Resinet_BasicVariableSet_PowerConsumption", new List<string>() { "globalRadiation", "relativeHumidity", "airTemperature", "oneHourPrecipitationSum", "age", "dayLength", "hoursAfterSunrise" } }
      ,{ "Resinet_BasicVariableSet_BatterySOC", new List<string>() { "globalRadiation", "globalRadiationSum1h", "globalRadiationSum2h", "globalRadiationSum3h", "globalRadiationSum7to12h", "globalRadiationSum13to24h", "relativeHumidity", "airTemperature", "oneHourPrecipitationSum", "age", "dayLength", "hoursAfterSunrise" } }
      ,{ "Resinet_ReducedVariableSet_PvProduction", new List<string>() { "globalRadiation", "age", "hoursAfterSunrise" } }
      ,{ "Resinet_ReducedVariableSet_PowerConsumption", new List<string>() { "dayLength", "hoursAfterSunrise" } }
      ,{ "Resinet_ReducedVariableSet_BatterySOC", new List<string>() { "globalRadiation", "globalRadiationSum2h", "globalRadiationSum7to12h" } }

    };

    public static string Resinet_TargetVariable_PvProduction = "pvProduction";
    public static string Resinet_TargetVariable_PowerConsumption = "powerConsumption";
    public static string Resinet_TargetVariable_BatterySOC = "batterySOC";
  }
}
