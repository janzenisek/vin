using System.Data;

namespace VIN.Demo {
  public class Program {
    public static void Main(string[] args) {
      // TODO: implement a demo that shows how to use the VIN library with the sample datasets and the implemented algorithms

      // For a simple VIN demo, we could use 3 modeling targets (pvProduction, powerConsumption, batterySOC) on the reduced variable set of the Resinet dataset, and show how to compute the feature impacts using PFI and SHAP, and how to compare the resulting graphs using the implemented graph comparison metrics (Spearman, NDCG, Scaled Cosine, Jaccard, Gini) and how to compute the difference graph and the difference hotpath.
    }



    public static Dictionary<string, string> Datasets = new Dictionary<string, string>()
    {
       { "Resinet", @"..\..\..\sample-data\resinet.csv" }
    };

    public static Dictionary<string, List<string>> InputVariables = new Dictionary<string, List<string>>()
    {
       { "Resinet_BasicVariableSet_PvProduction", new List<string>() { "globalRadiation", "globalRadiationSum1h", "relativeHumidity", "airTemperature", "oneHourPrecipitationSum", "age", "dayLength", "hoursAfterSunrise" } }
      ,{ "Resinet_BasicVariableSet_PowerConsumption", new List<string>() { "globalRadiation", "relativeHumidity", "airTemperature", "oneHourPrecipitationSum", "age", "dayLength", "hoursAfterSunrise" } }
      ,{ "Resinet_BasicVariableSet_BatterySOC", new List<string>() { "globalRadiation", "globalRadiationSum1h", "globalRadiationSum2h", "globalRadiationSum3h", "globalRadiationSumFrame07to12h", "globalRadiationSumFrame13to24h", "relativeHumidity", "airTemperature", "oneHourPrecipitationSum", "age", "dayLength", "hoursAfterSunrise" } }
      ,{ "Resinet_ReducedVariableSet_PvProduction", new List<string>() { "globalRadiation", "age", "hoursAfterSunrise" } }
      ,{ "Resinet_ReducedVariableSet_PowerConsumption", new List<string>() { "dayLength", "hoursAfterSunrise" } }
      ,{ "Resinet_ReducedVariableSet_BatterySOC", new List<string>() { "globalRadiation", "globalRadiationSum2h", "globalRadiationSumFrame07to12h" } }

    };

    public static string Resinet_TargetVariable_PvProduction = "pvProduction";
    public static string Resinet_TargetVariable_PowerConsumption = "powerConsumption";
    public static string Resinet_TargetVariable_BatterySOC = "batterySOC";
  }
}