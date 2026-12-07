namespace VIN.Core {
  /// <summary>
  /// A directed, weighted edge: <see cref="Source"/> (input variable) influences <see cref="Target"/> (modeled variable)
  /// with an impact of <see cref="Weight"/>.
  /// </summary>
  public class Edge : IEdge {
    public string Label { get; set; }
    public double Weight { get; set; }
    public INode Source { get; }
    public INode Target { get; }

    public Edge(INode source, INode target, double weight = double.NaN, string? label = null) {
      Source = source;
      Target = target;
      Weight = weight;
      Label = label ?? DefaultLabel(source.Label, target.Label);
    }

    public static string DefaultLabel(string source, string target) => $"{source}->{target}";

    public override string ToString() => $"{Source.Label} -> {Target.Label} ({Weight:F4})";
  }
}
