# UML Class Diagram (conceptual)

```mermaid
classDiagram
    class Graph {
      +Nodes
      +Adjacency
      +ConnectedComponents()
    }
    class DijkstraRouter {
      +FindRoute(graph, start, goal)
      +FindNearest(graph, start, candidates)
    }
    class AStarRouter {
      +FindRoute(graph, start, goal)
    }
    class KdTree {
      +NearestXY(x, y)
      +KNearestXY(x, y, k)
    }
    class MinHeap
    class Trie
    class LruCache
    class MediRouteDbContext
    class EmergencyService
    class DispatchService
    class OrderService
    class DeliveryService
    class InventoryService
    class EmergencyController
    class CustomerController
    class RiderController
    class AdminController

    DijkstraRouter --> Graph
    AStarRouter --> Graph
    DijkstraRouter --> MinHeap
    KdTree --> Graph
    InventoryService --> Trie
    DeliveryService --> MinHeap
    EmergencyService --> MediRouteDbContext
    DispatchService --> MediRouteDbContext
    OrderService --> MediRouteDbContext
    InventoryService --> MediRouteDbContext
    DeliveryService --> MediRouteDbContext
    EmergencyController --> EmergencyService
    CustomerController --> OrderService
    RiderController --> DeliveryService
    AdminController --> InventoryService
```

This is a conceptual view of the major types and dependencies; the source projects remain authoritative for exact method signatures.
