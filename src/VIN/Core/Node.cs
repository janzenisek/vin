namespace VIN.Core {
  /// <summary>
  /// A variable of a variable interaction network. <see cref="Score"/> is free for annotations,
  /// e.g. the accuracy (R²) of the model that estimates this variable.
  /// </summary>
  public class Node : INode {
    private readonly List<IEdge> inEdges = new();
    private readonly List<IEdge> outEdges = new();

    public string Label { get; set; }
    public double Score { get; set; } = double.NaN;

    public IEnumerable<IEdge> InEdges => inEdges;
    public IEnumerable<IEdge> OutEdges => outEdges;
    public int InDegree => inEdges.Count;
    public int OutDegree => outEdges.Count;
    public int Degree => InDegree + OutDegree;

    public Node(string label, double score = double.NaN) {
      Label = label;
      Score = score;
    }

    public void AddEdge(IEdge edge) {
      if (ReferenceEquals(edge.Target, this) && !inEdges.Contains(edge)) inEdges.Add(edge);
      if (ReferenceEquals(edge.Source, this) && !outEdges.Contains(edge)) outEdges.Add(edge);
    }

    public void RemoveEdge(IEdge edge) {
      inEdges.Remove(edge);
      outEdges.Remove(edge);
    }

    public override string ToString() => double.IsNaN(Score) ? Label : $"{Label} ({Score:F3})";
  }
}
