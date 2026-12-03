namespace VIN.Core {
  public interface IEdge {
    string Label { get; set; }
    double Weight { get; set; }

    IEdge Source { get; }
    IEdge Target { get; }
  }
}
