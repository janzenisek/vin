namespace VIN.Core {
  public class Evaluation {

    // Spearman = Spearman's rank correlation coefficient
    public static double CompareGraphs_Spearman(IGraph graph1, IGraph graph2) {
      // TODO
      return 0.0;
    }

    // NDCG = Normalized Discounted Cumulative Gain
    public static double CompareGraphs_NDCG(IGraph graph1, IGraph graph2) {
      // TODO
      return 0.0;
    }

    // Scaled Cosine = Cosine Similarity scaled to the range [0, 1]
    public static double CompareGraphs_ScaledCosine(IGraph graph1, IGraph graph2) {
      // TODO
      return 0.0;
    }

    // Jaccard = Jaccard Index
    public static double CompareGraphs_Jaccard(IGraph graph1, IGraph graph2) {
      // TODO
      return 0.0;
    }

    public static double CompareGraphs_Gini(IGraph graph1, IGraph graph2) {
      // TODO
      return 0.0;
    }

    public static IGraph ComputeDifferenceGraph(IGraph graph1, IGraph graph2) {
      // TODO: compute a graph that represents the difference (weights) between graph1 and graph2
      return null;
    }

    public static IGraph ComputeDifferenceHotpath(IGraph graph1, IGraph graph2) {
      // TODO: compute a graph that represents the difference (weights) between graph1 and graph2, but only for the so-called hotpath (the path with the highest weights == the path with the highest differences)
      return null;
    }    

  }
}
