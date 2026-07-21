using System;
using System.Collections.Generic;
using System.Text;

namespace Vin.Core {
  public interface INode {
    string Label { get; set; }
    double Score { get; set; }

    IEnumerable<IEdge> InEdges { get; }
    IEnumerable<IEdge> OutEdges { get; }
    int InDegree { get; }
    int OutDegree { get; }
    int Degree { get; }
    void AddEdge(IEdge edge);
    void RemoveEdge(IEdge edge);

  }
}
