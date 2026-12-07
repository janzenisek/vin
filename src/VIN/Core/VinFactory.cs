using GPSR.Core;
using GPSR.Data;

namespace VIN.Core {

  /// <summary>A trained GPSR model (its best program) together with the modeling task it was trained for.</summary>
  public record TargetModel(GPSR.Core.Task Task, Algorithm Model) {
    public string Target => Task.TargetVariable;
  }

  /// <summary>
  /// Builds variable interaction networks (VINs): every modeled target variable becomes a node whose incoming edges
  /// come from the input variables of its model, weighted by their (relative) impact on the model's output.
  /// The impacts are evaluated on the given data, so the same models applied to different data (e.g. a later time
  /// window) produce a VIN that reflects how the variable interactions behave there.
  /// </summary>
  public static class VinFactory {

    /// <param name="normalize">Scale the impacts of each target's inputs so that they sum up to 1.</param>
    /// <param name="pruneThreshold">Edges with a (normalized) weight below this value are removed.</param>
    /// <param name="decycle">Remove the weakest edges of directed cycles (targets that model each other).</param>
    public static Graph Create(string name, IEnumerable<TargetModel> models, DataSet data, ImpactMethod method,
                               bool normalize = true, double pruneThreshold = 0.0, bool decycle = false) {
      var g = new Graph(name);
      foreach (var m in models) {
        var impacts = Extraction.ComputeFeatureImpacts(method, m.Model, data, m.Task);
        if (normalize) impacts = Extraction.Normalize(impacts);

        g.GetOrAddNode(m.Target, Extraction.ComputeR2(m.Model, data, m.Task));
        foreach (var (input, impact) in impacts) {
          g.AddEdge(null, input, m.Target, impact);
        }
      }
      if (pruneThreshold > 0) g.Prune(pruneThreshold);
      if (decycle) g.Decycle();
      return g;
    }
  }
}
