namespace VIN.Core {
  public interface IEdge {
    string Label { get; set; }
    double Weight { get; set; }

    INode Source { get; }
    INode Target { get; }
  }
}
