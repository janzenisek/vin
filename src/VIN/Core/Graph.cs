using System.Globalization;
using System.Text;

namespace VIN.Core {
  /// <summary>
  /// Directed, weighted graph used to represent variable interaction networks (VINs).
  /// Nodes are identified by their label; edges by their (source, target) pair.
  /// </summary>
  public class Graph : IGraph {
    private HashSet<INode> nodes = new();
    private HashSet<IEdge> edges = new();

    public string Name { get; set; }

    public HashSet<INode> Nodes {
      get => nodes;
      set { var newNodes = value.ToList(); Clear(); AddNodes(newNodes); }
    }

    public HashSet<IEdge> Edges {
      get => edges;
      set {
        var newEdges = value.ToList();
        foreach (var e in edges.ToList()) RemoveEdge(e);
        AddEdges(newEdges);
      }
    }

    public Graph(string name = "VIN") {
      Name = name;
    }

    public void Clear() {
      nodes = new HashSet<INode>();
      edges = new HashSet<IEdge>();
    }

    #region Nodes

    public INode? GetNode(string label) => nodes.FirstOrDefault(n => n.Label == label);

    /// <summary>Adds a node; if a node with the same label exists, it is kept and its score is updated (if given).</summary>
    public void AddNode(INode node) => GetOrAddNode(node.Label, node.Score);

    public void AddNodes(IEnumerable<INode> nodes) {
      foreach (var n in nodes) AddNode(n);
    }

    public INode GetOrAddNode(string label, double score = double.NaN) {
      var n = GetNode(label);
      if (n == null) {
        n = new Node(label, score);
        nodes.Add(n);
      } else if (!double.IsNaN(score)) {
        n.Score = score;
      }
      return n;
    }

    #endregion Nodes

    #region Edges

    public IEdge? GetEdge(string sourceLabel, string targetLabel) =>
      edges.FirstOrDefault(e => e.Source.Label == sourceLabel && e.Target.Label == targetLabel);

    /// <summary>
    /// Adds an edge between the nodes of this graph that carry the same labels as the edge's source and target
    /// (missing nodes are created). An existing edge between the same nodes gets the new weight and label.
    /// </summary>
    public void AddEdge(IEdge edge) => AddEdge(edge.Label, edge.Source, edge.Target, edge.Weight);

    public void AddEdge(string label, INode source, INode target, double weight = double.NaN) =>
      AddEdge(label, source.Label, target.Label, weight, source.Score, target.Score);

    public IEdge AddEdge(string? label, string source, string target, double weight = double.NaN,
                         double sourceScore = double.NaN, double targetScore = double.NaN) {
      var s = GetOrAddNode(source, sourceScore);
      var t = GetOrAddNode(target, targetScore);
      var existing = GetEdge(source, target);
      if (existing != null) {
        existing.Weight = weight;
        if (label != null) existing.Label = label;
        return existing;
      }
      var e = new Edge(s, t, weight, label);
      edges.Add(e);
      s.AddEdge(e);
      t.AddEdge(e);
      return e;
    }

    public void AddEdges(IEnumerable<IEdge> edges) {
      foreach (var e in edges.ToList()) AddEdge(e);
    }

    public void RemoveEdge(IEdge edge) {
      if (!edges.Remove(edge)) return;
      edge.Source.RemoveEdge(edge);
      edge.Target.RemoveEdge(edge);
    }

    /// <summary>Removes all edges whose (NaN-safe) weight is below the given threshold.</summary>
    public void Prune(double threshold) {
      foreach (var e in edges.Where(e => WeightOf(e) < threshold).ToList()) RemoveEdge(e);
    }

    /// <summary>Removes all nodes without any edge.</summary>
    public void RemoveIsolatedNodes() => nodes.RemoveWhere(n => n.Degree == 0);

    #endregion Edges

    #region Cycles

    /// <summary>
    /// Makes the graph acyclic: self loops are removed, then, as long as a directed cycle exists,
    /// the weakest edge of that cycle (the least relevant interaction) is removed.
    /// </summary>
    public void Decycle() {
      foreach (var e in edges.Where(e => ReferenceEquals(e.Source, e.Target)).ToList()) RemoveEdge(e);

      List<IEdge>? cycle;
      while ((cycle = FindCycle()) != null) {
        RemoveEdge(cycle.OrderBy(WeightOf).ThenBy(e => e.Label, StringComparer.Ordinal).First());
      }
    }

    public IGraph GetDecycledGraph() {
      var g = (Graph)Clone();
      g.Decycle();
      return g;
    }

    /// <summary>Returns the edges of one directed cycle, or null if the graph is acyclic.</summary>
    public List<IEdge>? FindCycle() {
      var state = nodes.ToDictionary(n => n, _ => 0); // 0 = unvisited, 1 = on stack, 2 = done
      var path = new Stack<IEdge>();

      List<IEdge>? Visit(INode n) {
        state[n] = 1;
        foreach (var e in n.OutEdges.OrderBy(e => e.Target.Label, StringComparer.Ordinal)) {
          path.Push(e);
          if (state[e.Target] == 1) {
            // collect the edges from the start of the cycle (e.Target) up to e
            var cycle = new List<IEdge>();
            foreach (var pe in path) {
              cycle.Add(pe);
              if (ReferenceEquals(pe.Source, e.Target)) break;
            }
            return cycle;
          }
          if (state[e.Target] == 0) {
            var c = Visit(e.Target);
            if (c != null) return c;
          }
          path.Pop();
        }
        state[n] = 2;
        return null;
      }

      foreach (var n in nodes.OrderBy(n => n.Label, StringComparer.Ordinal)) {
        if (state[n] != 0) continue;
        var c = Visit(n);
        if (c != null) return c;
      }
      return null;
    }

    /// <summary>Topological order of the nodes (Kahn); throws if the graph contains a cycle.</summary>
    public List<INode> TopologicalOrder() {
      var indeg = nodes.ToDictionary(n => n, n => n.InDegree);
      var ready = new SortedSet<INode>(nodes.Where(n => indeg[n] == 0), Comparer<INode>.Create((a, b) => string.CompareOrdinal(a.Label, b.Label)));
      var order = new List<INode>();
      while (ready.Count > 0) {
        var n = ready.Min!;
        ready.Remove(n);
        order.Add(n);
        foreach (var e in n.OutEdges) {
          if (--indeg[e.Target] == 0) ready.Add(e.Target);
        }
      }
      if (order.Count != nodes.Count) throw new InvalidOperationException("Graph contains a cycle; call Decycle() first.");
      return order;
    }

    #endregion Cycles

    #region Matrix, copy and export

    /// <summary>Node order used by <see cref="GetAdjacencyMatrix"/>: labels in ordinal order.</summary>
    public IReadOnlyList<string> GetNodeOrder() => nodes.Select(n => n.Label).OrderBy(l => l, StringComparer.Ordinal).ToList();

    /// <summary>Weighted adjacency matrix A[source, target] in the order of <see cref="GetNodeOrder"/>; NaN weights count as 1.</summary>
    public double[,] GetAdjacencyMatrix() {
      var order = GetNodeOrder();
      var idx = order.Select((l, i) => (l, i)).ToDictionary(x => x.l, x => x.i);
      var m = new double[order.Count, order.Count];
      foreach (var e in edges) {
        m[idx[e.Source.Label], idx[e.Target.Label]] = double.IsNaN(e.Weight) ? 1.0 : e.Weight;
      }
      return m;
    }

    public IGraph Clone() {
      var g = new Graph(Name);
      foreach (var n in nodes) g.GetOrAddNode(n.Label, n.Score);
      foreach (var e in edges) g.AddEdge(e.Label, e.Source.Label, e.Target.Label, e.Weight);
      return g;
    }

    /// <summary>Graphviz DOT representation; pen width scales with the edge weight.</summary>
    public string ToDot() {
      var inv = CultureInfo.InvariantCulture;
      var max = edges.Select(WeightOf).DefaultIfEmpty(0).Max();
      var sb = new StringBuilder();
      sb.AppendLine($"digraph \"{Name}\" {{");
      sb.AppendLine("  rankdir=LR;");
      sb.AppendLine("  node [shape=box, style=rounded];");
      foreach (var n in nodes.OrderBy(n => n.Label, StringComparer.Ordinal)) {
        var label = double.IsNaN(n.Score) ? n.Label : string.Format(inv, "{0}\\n{1:F3}", n.Label, n.Score);
        var shape = n.InDegree > 0 ? ", style=\"rounded,bold\"" : "";
        sb.AppendLine($"  \"{n.Label}\" [label=\"{label}\"{shape}];");
      }
      foreach (var e in edges.OrderBy(e => e.Source.Label, StringComparer.Ordinal).ThenBy(e => e.Target.Label, StringComparer.Ordinal)) {
        var w = WeightOf(e);
        var pen = max > 0 ? 0.5 + 4.5 * w / max : 1.0;
        sb.AppendLine(string.Format(inv, "  \"{0}\" -> \"{1}\" [label=\"{2:F3}\", penwidth={3:F2}];", e.Source.Label, e.Target.Label, w, pen));
      }
      sb.AppendLine("}");
      return sb.ToString();
    }

    public override string ToString() {
      var sb = new StringBuilder();
      sb.AppendLine($"{Name}: {nodes.Count} nodes, {edges.Count} edges");
      foreach (var t in nodes.Where(n => n.InDegree > 0).OrderBy(n => n.Label, StringComparer.Ordinal)) {
        sb.AppendLine($"  {t}");
        foreach (var e in t.InEdges.OrderByDescending(WeightOf)) {
          sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "    <- {0,-28} {1,8:F4}", e.Source.Label, e.Weight));
        }
      }
      return sb.ToString();
    }

    internal static double WeightOf(IEdge e) => double.IsNaN(e.Weight) ? 0.0 : e.Weight;

    #endregion Matrix, copy and export
  }
}
