namespace VIN.Core {
  public interface IGraph {

    HashSet<INode> Nodes { get; set; }

    HashSet<IEdge> Edges { get; set; }
    void Clear();

    void AddNode(INode node);
    void AddNodes(IEnumerable<INode> nodes);

    void AddEdge(IEdge edge);
    void AddEdge(string label, INode source, INode target, double weight = double.NaN);
    void AddEdges(IEnumerable<IEdge> edges);
    void RemoveEdge(IEdge edge);

    INode? GetNode(string label);
    IEdge? GetEdge(string sourceLabel, string targetLabel);

    void Decycle();
    IGraph GetDecycledGraph();
    double[,] GetAdjacencyMatrix();
    IReadOnlyList<string> GetNodeOrder();
    IGraph Clone();
  }
}
