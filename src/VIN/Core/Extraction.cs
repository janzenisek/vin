using GPSR.Core;
using GPSR.Data;

namespace VIN.Core {

  public enum ImpactMethod {
    /// <summary>Permutation feature importance: increase of the NMSE when one input is shuffled.</summary>
    PFI,
    /// <summary>Mean absolute SHAP value, estimated by Monte Carlo sampling of feature permutations.</summary>
    SHAP
  }

  /// <summary>
  /// Extraction of variable impacts (feature importances) from trained GPSR models.
  /// All methods are model-agnostic: they only use <see cref="Algorithm.Predict(DataSet)"/>, i.e. the best program found.
  /// </summary>
  public class Extraction {

    /// <summary>
    /// Permutation feature importance (Breiman 2001; Fisher et al. 2019): for every input variable, the column is
    /// shuffled <paramref name="repetitions"/> times and the mean increase of the NMSE w.r.t. the unpermuted data is
    /// reported (clipped at 0). The data set must contain all input variables and the target variable of the task.
    /// </summary>
    public static Dictionary<string, double> ComputeFeatureImpacts_PFI(Algorithm alg, DataSet data, GPSR.Core.Task task) =>
      ComputeFeatureImpacts_PFI(alg, data, task, repetitions: 5, seed: 42);

    public static Dictionary<string, double> ComputeFeatureImpacts_PFI(Algorithm alg, DataSet data, GPSR.Core.Task task, int repetitions, int seed) {
      var rng = new Random(seed);
      var target = GetColumn(data, task.TargetVariable);
      var inputs = task.InputVariables.ToDictionary(v => v, v => GetColumn(data, v));

      var baseline = Nmse(target, alg.Predict(CreateInputDataSet(inputs)));
      var impacts = new Dictionary<string, double>();

      foreach (var v in task.InputVariables) {
        double sum = 0.0;
        for (int r = 0; r < repetitions; r++) {
          var permuted = new Dictionary<string, double[]>(inputs) { [v] = Shuffle(inputs[v], rng) };
          sum += Nmse(target, alg.Predict(CreateInputDataSet(permuted))) - baseline;
        }
        var impact = sum / repetitions;
        impacts[v] = double.IsFinite(impact) ? Math.Max(0.0, impact) : 0.0;
      }
      return impacts;
    }

    /// <summary>
    /// Global SHAP impacts: mean absolute Shapley value per input variable. Shapley values are estimated with the
    /// Monte Carlo permutation sampling scheme of Štrumbelj and Kononenko (2014), using rows of <paramref name="data"/>
    /// both as explained instances and as background (reference) distribution, i.e. interventional SHAP.
    /// </summary>
    public static Dictionary<string, double> ComputeFeatureImpacts_SHAP(Algorithm alg, DataSet data, GPSR.Core.Task task) =>
      ComputeFeatureImpacts_SHAP(alg, data, task, instances: 200, permutations: 20, seed: 42);

    public static Dictionary<string, double> ComputeFeatureImpacts_SHAP(Algorithm alg, DataSet data, GPSR.Core.Task task, int instances, int permutations, int seed) {
      var rng = new Random(seed);
      var vars = task.InputVariables.ToArray();
      int p = vars.Length;
      var cols = vars.Select(v => GetColumn(data, v)).ToArray();
      int n = cols.Length > 0 ? cols[0].Length : 0;
      if (p == 0 || n == 0) return vars.ToDictionary(v => v, _ => 0.0);

      instances = Math.Min(instances, n);
      var explained = SampleIndices(n, instances, rng);

      // Build one batch: for each (instance, permutation) a chain of p+1 rows; row k of the chain takes the first k
      // features of the permutation from the explained instance x and all others from a random background row z.
      int chain = p + 1;
      int rows = instances * permutations * chain;
      var batch = new double[p][];
      for (int j = 0; j < p; j++) batch[j] = new double[rows];
      var orders = new int[instances * permutations][];

      int c = 0;
      foreach (var xi in explained) {
        for (int m = 0; m < permutations; m++, c++) {
          var order = Enumerable.Range(0, p).OrderBy(_ => rng.Next()).ToArray();
          orders[c] = order;
          int zi = rng.Next(n);
          var fromX = new bool[p];
          for (int k = 0; k < chain; k++) {
            if (k > 0) fromX[order[k - 1]] = true;
            int row = c * chain + k;
            for (int j = 0; j < p; j++) batch[j][row] = fromX[j] ? cols[j][xi] : cols[j][zi];
          }
        }
      }

      var predictions = alg.Predict(CreateInputDataSet(vars.Select((v, j) => (v, batch[j])).ToDictionary(x => x.v, x => x.Item2)));

      // phi_j(x) = mean over permutations of f(x_{S ∪ j}) - f(x_S); global impact = mean |phi_j(x)| over instances
      var abs = new double[p];
      var counts = new int[p];
      for (int i = 0; i < instances; i++) {
        var phi = new double[p];
        var valid = new int[p];
        for (int m = 0; m < permutations; m++) {
          int cc = i * permutations + m;
          for (int k = 1; k < chain; k++) {
            var d = predictions[cc * chain + k] - predictions[cc * chain + k - 1];
            if (!double.IsFinite(d)) continue;
            phi[orders[cc][k - 1]] += d;
            valid[orders[cc][k - 1]]++;
          }
        }
        for (int j = 0; j < p; j++) {
          if (valid[j] == 0) continue;
          abs[j] += Math.Abs(phi[j] / valid[j]);
          counts[j]++;
        }
      }

      return vars.Select((v, j) => (v, j)).ToDictionary(x => x.v, x => counts[x.j] > 0 ? abs[x.j] / counts[x.j] : 0.0);
    }

    public static Dictionary<string, double> ComputeFeatureImpacts(ImpactMethod method, Algorithm alg, DataSet data, GPSR.Core.Task task) =>
      method switch {
        ImpactMethod.PFI => ComputeFeatureImpacts_PFI(alg, data, task),
        ImpactMethod.SHAP => ComputeFeatureImpacts_SHAP(alg, data, task),
        _ => throw new ArgumentOutOfRangeException(nameof(method))
      };

    /// <summary>Scales impacts to relative impacts that sum up to 1 (all zero if there is no impact at all).</summary>
    public static Dictionary<string, double> Normalize(Dictionary<string, double> impacts) {
      var sum = impacts.Values.Where(double.IsFinite).Sum();
      return impacts.ToDictionary(x => x.Key, x => sum > 0 && double.IsFinite(x.Value) ? x.Value / sum : 0.0);
    }

    /// <summary>Coefficient of determination (R²) of the model's best program on the given data.</summary>
    public static double ComputeR2(Algorithm alg, DataSet data, GPSR.Core.Task task) {
      var target = GetColumn(data, task.TargetVariable);
      var inputs = task.InputVariables.ToDictionary(v => v, v => GetColumn(data, v));
      return 1.0 - Nmse(target, alg.Predict(CreateInputDataSet(inputs)));
    }

    #region Helpers

    internal static double[] GetColumn(DataSet data, string variable) {
      if (!data.Series.TryGetValue(variable, out var s) || s is not Series<double> ds)
        throw new ArgumentException($"Data set does not contain a numeric variable '{variable}'.");
      return ds.Values.ToArray();
    }

    internal static DataSet CreateInputDataSet(Dictionary<string, double[]> columns) {
      var ds = new DataSet();
      foreach (var (name, values) in columns) {
        ds.Series[name] = new Series<double> { Name = name, Values = new List<double>(values) };
      }
      return ds;
    }

    /// <summary>Normalized mean squared error (MSE / variance of the target) over all rows with a finite prediction.</summary>
    internal static double Nmse(double[] target, double[] estimated) {
      double mean = 0.0; int n = 0;
      for (int i = 0; i < target.Length; i++) {
        if (!double.IsFinite(estimated[i])) continue;
        mean += target[i]; n++;
      }
      if (n < 2) return double.NaN;
      mean /= n;
      double sse = 0.0, sst = 0.0;
      for (int i = 0; i < target.Length; i++) {
        if (!double.IsFinite(estimated[i])) continue;
        var e = target[i] - estimated[i];
        var d = target[i] - mean;
        sse += e * e; sst += d * d;
      }
      return sst > 0 ? sse / sst : double.NaN;
    }

    private static double[] Shuffle(double[] values, Random rng) {
      var copy = (double[])values.Clone();
      rng.Shuffle(copy);
      return copy;
    }

    private static int[] SampleIndices(int n, int k, Random rng) {
      var idx = Enumerable.Range(0, n).ToArray();
      rng.Shuffle(idx);
      return idx.Take(k).ToArray();
    }

    #endregion Helpers
  }
}
