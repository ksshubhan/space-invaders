namespace NEA_Project_Prototype
{
    using System;
    using System.Collections.Generic;
    class Program
    {
        static void Main(string[] args)
        {
            Graph graph = new Graph(4);

            // Sample graph
            graph.AddEdge(0, 1);
            graph.AddEdge(0, 2);
            graph.AddEdge(1, 2);
            graph.AddEdge(2, 0);
            graph.AddEdge(2, 3);
            graph.AddEdge(3, 3);

            Console.WriteLine("Depth First Search (DFS) traversal starting from vertex 1:");
            graph.DFS(1);
            Console.WriteLine("");
            
            Console.WriteLine("Depth First Search (DFS) traversal starting from vertex 2:");
            graph.DFS(2);
            Console.WriteLine("");
        }

        class Graph
        {
            private int V; // Number of vertices
            private List<int>[] adj; // Adjacency list

            public Graph(int v)
            {
                V = v;
                adj = new List<int>[v];
                for (int i = 0; i < v; ++i)
                {
                    adj[i] = new List<int>();
                }
            }

            // Function to add an edge to the graph
            public void AddEdge(int v, int w)
            {
                adj[v].Add(w);
            }

            // Depth First Search traversal
            private void DFS(int v, bool[] visited)
            {
                visited[v] = true;
                Console.Write(v + " ");

                foreach (int i in adj[v])
                {
                    if (!visited[i])
                    {
                        DFS(i, visited);
                    }
                }
            }

            // Depth First Search traversal starting from given vertex
            public void DFS(int v)
            {
                bool[] visited = new bool[V];

                DFS(v, visited);
            }

        }
    }
}
