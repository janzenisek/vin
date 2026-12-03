using GPSR.Core;
using GPSR.Data;

namespace Core {
  public class Extraction {

    public static Dictionary<string, double> ComputeFeatureImpacts_PFI(Algorithm alg, DataSet data, GPSR.Core.Task task) {
      // TODO: compute the feature impacts using permutation feature importance (PFI)
      return new Dictionary<string, double>();
    }

    public static Dictionary<string, double> ComputeFeatureImpacts_SHAP(Algorithm alg, DataSet data, GPSR.Core.Task task) {
      // TODO: compute the feature impacts using SHAP (SHapley Additive exPlanations)
      return new Dictionary<string, double>();
    }

  }
}
