namespace VIN.Core {

  /// <summary>
  /// Comparison of two VINs, e.g. a reference VIN (training period) and a VIN of a later period, to detect and
  /// localize concept drift. All similarity measures operate on the edge-weight vectors of both graphs over the union
  /// of their edges (identified by source and target label; a missing edge has weight 0) and return values in [0, 1],
  /// where 1 means identical interaction structure.
  /// </summary>
  public class Evaluation {

    /// <summary>Edges with a weight above this value count as present (Jaccard).</summary>
    public static double EdgePresenceThreshold { get; set; } = 1e-6;

    // Spearman = Spearman's rank correlation coefficient
    /// <summary>
    /// Spearman's rank correlation of the edge weights, mapped from [-1, 1] to [0, 1] by (rho + 1) / 2.
    /// Ties get average ranks.
    /// </summary>
    public static double CompareGraphs_Spearman(IGraph graph1, IGraph graph2) {
      var (w1, w2) = GetWeightVectors(graph1, graph2);
      if (w1.Length == 0) return 1.0;
      var rho = PearsonR(Ranks(w1), Ranks(w2));
      if (double.IsNaN(rho)) return w1.SequenceEqual(w2) ? 1.0 : 0.5; // constant vector(s): no rank information
      return (rho + 1.0) / 2.0;
    }

    // NDCG = Normalized Discounted Cumulative Gain
    /// <summary>
    /// NDCG of the edge ranking of <paramref name="graph2"/> (edges sorted by descending weight) with the edge weights
    /// of the reference <paramref name="graph1"/> as relevance: DCG = sum_i rel_i / log2(i + 1), normalized by the DCG
    /// of the ideal (reference) ranking. Emphasizes agreement on the most important interactions.
    /// </summary>
    public static double CompareGraphs_NDCG(IGraph graph1, IGraph graph2) {
      var keys = GetEdgeKeys(graph1, graph2);
      var w1 = Weights(graph1, keys);
      var w2 = Weights(graph2, keys);

      var ranking = Enumerable.Range(0, keys.Count)
        .OrderByDescending(i => w2[i]).ThenBy(i => w1[i]) // pessimistic tie breaking
        .Select(i => w1[i]);
      var ideal = w1.OrderByDescending(w => w);

      var dcg = Dcg(ranking);
      var idcg = Dcg(ideal);
      return idcg > 0 ? dcg / idcg : 1.0;
    }

    // Scaled Cosine = Cosine Similarity scaled to the range [0, 1]
    /// <summary>Cosine similarity of the edge-weight vectors, mapped from [-1, 1] to [0, 1] by (cos + 1) / 2.</summary>
    public static double CompareGraphs_ScaledCosine(IGraph graph1, IGraph graph2) {
      var (w1, w2) = GetWeightVectors(graph1, graph2);
      double dot = 0, n1 = 0, n2 = 0;
      for (int i = 0; i < w1.Length; i++) {
        dot += w1[i] * w2[i];
        n1 += w1[i] * w1[i];
        n2 += w2[i] * w2[i];
      }
      if (n1 == 0 && n2 == 0) return 1.0;
      if (n1 == 0 || n2 == 0) return 0.5;
      var cos = dot / (Math.Sqrt(n1) * Math.Sqrt(n2));
      return (Math.Clamp(cos, -1.0, 1.0) + 1.0) / 2.0;
    }

    // Jaccard = Jaccard Index
    /// <summary>
    /// Jaccard index |E1 ∩ E2| / |E1 ∪ E2| of the edge sets, where an edge is present if its weight exceeds
    /// <see cref="EdgePresenceThreshold"/> (structural comparison, weights are ignored otherwise).
    /// </summary>
    public static double CompareGraphs_Jaccard(IGraph graph1, IGraph graph2) {
      var e1 = PresentEdges(graph1);
      var e2 = PresentEdges(graph2);
      var union = e1.Union(e2).Count();
      return union == 0 ? 1.0 : (double)e1.Intersect(e2).Count() / union;
    }

    /// <summary>
    /// Compares the concentration of the interaction strength: 1 - |Gini(w1) - Gini(w2)|, where Gini is the Gini
    /// coefficient of a graph's edge weights over the union of edges. Low values indicate that the impact moved from
    /// few dominant interactions to many (or vice versa).
    /// </summary>
    public static double CompareGraphs_Gini(IGraph graph1, IGraph graph2) {
      var (w1, w2) = GetWeightVectors(graph1, graph2);
      return 1.0 - Math.Abs(Gini(w1) - Gini(w2));
    }

    /// <summary>Gini coefficient of a graph's edge weights (0 = all equal, → 1 = concentrated on one edge).</summary>
    public static double Gini(IGraph graph) => Gini(graph.Edges.Select(Graph.WeightOf).ToArray());

    /// <summary>All similarity measures at once (name → value in [0, 1]).</summary>
    public static Dictionary<string, double> CompareGraphs(IGraph graph1, IGraph graph2) => new() {
      ["Spearman"] = CompareGraphs_Spearman(graph1, graph2),
      ["NDCG"] = CompareGraphs_NDCG(graph1, graph2),
      ["ScaledCosine"] = CompareGraphs_ScaledCosine(graph1, graph2),
      ["Jaccard"] = CompareGraphs_Jaccard(graph1, graph2),
      ["Gini"] = CompareGraphs_Gini(graph1, graph2),
    };

    /// <summary>
    /// Difference graph: union of nodes and edges of both graphs; every edge weight is |w1 - w2| and every node score
    /// is |s1 - s2| (e.g. change of a model's accuracy), if both scores are defined.
    /// </summary>
    public static IGraph ComputeDifferenceGraph(IGraph graph1, IGraph graph2) {
      var diff = new Graph($"Diff({Name(graph1)}, {Name(graph2)})");
      foreach (var label in graph1.Nodes.Select(n => n.Label).Union(graph2.Nodes.Select(n => n.Label)).OrderBy(l => l, StringComparer.Ordinal)) {
        var s1 = graph1.GetNode(label)?.Score ?? double.NaN;
        var s2 = graph2.GetNode(label)?.Score ?? double.NaN;
        diff.GetOrAddNode(label, Math.Abs(s1 - s2));
      }
      foreach (var (source, target) in GetEdgeKeys(graph1, graph2)) {
        var w1 = WeightOrZero(graph1, source, target);
        var w2 = WeightOrZero(graph2, source, target);
        diff.AddEdge(null, source, target, Math.Abs(w1 - w2));
      }
      return diff;
    }

    /// <summary>
    /// Hotpath of the difference graph: the directed path with the largest sum of weight differences, i.e. the chain
    /// of interactions that changed most. Cycles are removed first (weakest difference edge per cycle); the path is
    /// found by dynamic programming over a topological order (longest path in a DAG).
    /// </summary>
    public static IGraph ComputeDifferenceHotpath(IGraph graph1, IGraph graph2) {
      var diff = (Graph)ComputeDifferenceGraph(graph1, graph2).GetDecycledGraph();
      var hotpath = new Graph($"Hotpath({Name(graph1)}, {Name(graph2)})");

      var best = new Dictionary<INode, double>();
      var pred = new Dictionary<INode, IEdge?>();
      foreach (var n in diff.TopologicalOrder()) {
        best[n] = 0.0;
        pred[n] = null;
        foreach (var e in n.InEdges) {
          var v = best[e.Source] + Graph.WeightOf(e);
          if (v > best[n]) { best[n] = v; pred[n] = e; }
        }
      }
      if (best.Count == 0 || best.Values.Max() <= 0) return hotpath;

      var end = best.OrderByDescending(x => x.Value).ThenBy(x => x.Key.Label, StringComparer.Ordinal).First().Key;
      var path = new List<IEdge>();
      for (var e = pred[end]; e != null; e = pred[e.Source]) path.Add(e);
      path.Reverse();
      foreach (var e in path) {
        hotpath.AddEdge(e.Label, e.Source.Label, e.Target.Label, e.Weight, e.Source.Score, e.Target.Score);
      }
      return hotpath;
    }

    #region Helpers

    private static string Name(IGraph g) => (g as Graph)?.Name ?? "G";

    private static List<(string Source, string Target)> GetEdgeKeys(IGraph g1, IGraph g2) =>
      g1.Edges.Concat(g2.Edges)
        .Select(e => (e.Source.Label, e.Target.Label))
        .Distinct()
        .OrderBy(k => k.Item1, StringComparer.Ordinal).ThenBy(k => k.Item2, StringComparer.Ordinal)
        .ToList();

    private static double WeightOrZero(IGraph g, string source, string target) {
      var e = g.GetEdge(source, target);
      return e == null ? 0.0 : Graph.WeightOf(e);
    }

    private static double[] Weights(IGraph g, List<(string Source, string Target)> keys) =>
      keys.Select(k => WeightOrZero(g, k.Source, k.Target)).ToArray();

    private static (double[], double[]) GetWeightVectors(IGraph g1, IGraph g2) {
      var keys = GetEdgeKeys(g1, g2);
      return (Weights(g1, keys), Weights(g2, keys));
    }

    private static HashSet<(string, string)> PresentEdges(IGraph g) =>
      g.Edges.Where(e => Graph.WeightOf(e) > EdgePresenceThreshold).Select(e => (e.Source.Label, e.Target.Label)).ToHashSet();

    private static double Dcg(IEnumerable<double> relevances) =>
      relevances.Select((r, i) => r / Math.Log2(i + 2)).Sum();

    /// <summary>Ranks starting at 1; ties receive the average of their ranks.</summary>
    private static double[] Ranks(double[] values) {
      var order = Enumerable.Range(0, values.Length).OrderBy(i => values[i]).ToArray();
      var ranks = new double[values.Length];
      for (int i = 0; i < order.Length;) {
        int j = i;
        while (j + 1 < order.Length && values[order[j + 1]] == values[order[i]]) j++;
        var avg = (i + j) / 2.0 + 1.0;
        for (int k = i; k <= j; k++) ranks[order[k]] = avg;
        i = j + 1;
      }
      return ranks;
    }

    private static double PearsonR(double[] x, double[] y) {
      var mx = x.Average();
      var my = y.Average();
      double sxy = 0, sxx = 0, syy = 0;
      for (int i = 0; i < x.Length; i++) {
        sxy += (x[i] - mx) * (y[i] - my);
        sxx += (x[i] - mx) * (x[i] - mx);
        syy += (y[i] - my) * (y[i] - my);
      }
      return sxx > 0 && syy > 0 ? sxy / Math.Sqrt(sxx * syy) : double.NaN;
    }

    private static double Gini(double[] w) {
      if (w.Length == 0) return 0.0;
      var sorted = w.Select(Math.Abs).OrderBy(v => v).ToArray();
      var sum = sorted.Sum();
      if (sum <= 0) return 0.0;
      int n = sorted.Length;
      double weighted = 0;
      for (int i = 0; i < n; i++) weighted += (i + 1) * sorted[i];
      return (2.0 * weighted) / (n * sum) - (n + 1.0) / n;
    }

    #endregion Helpers
  }
}
