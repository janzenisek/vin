using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks.Dataflow;

namespace Vin.Core {
  public interface IEdge {
    string Label { get; set; }
    double Weight { get; set; }

    IEdge Source { get; }
    IEdge Target { get; }
  }
}
