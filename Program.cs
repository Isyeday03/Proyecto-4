using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;

namespace VuelosBaratos
{
    class Ciudad
    {
        public required string Codigo  { get; set; }
        public required string Nombre  { get; set; }
        public bool   EsHub   { get; set; }
    }

    class Vuelo
    {
        public required string Numero    { get; set; }
        public required string Origen    { get; set; }
        public required string Destino   { get; set; }
        public double Precio    { get; set; }
        public double Duracion  { get; set; }
        public required string Aerolinea { get; set; }
    }

    enum Criterio { Precio, Tiempo, Escalas }

    class ResultadoRuta
    {
        public List<string> Camino     { get; set; } = new();
        public List<Vuelo>  Tramos     { get; set; } = new();
        public double CostoTotal       { get; set; }
        public double TiempoTotal      { get; set; }
        public List<string> Log        { get; set; } = new();
        public double EjecucionMs      { get; set; }
        public bool   Encontrado       { get; set; }
    }

    // ── GRAFO: Lista de adyacencia ──────────────────────────────────────────
    class GrafoVuelos
    {
        private readonly Dictionary<string, List<Vuelo>> _adj     = new();
        private readonly Dictionary<string, Ciudad>      _ciudades = new();

        public IReadOnlyDictionary<string, Ciudad> Ciudades => _ciudades;
        public IEnumerable<Vuelo>  TodosVuelos => _adj.Values.SelectMany(v => v);
        public int NumCiudades => _ciudades.Count;
        public int NumVuelos   => _adj.Values.Sum(v => v.Count);

        public void AgregarCiudad(Ciudad c)
        {
            _ciudades[c.Codigo] = c;
            _adj.TryAdd(c.Codigo, new List<Vuelo>());
        }

        public void AgregarVuelo(Vuelo v)
        {
            _adj.TryAdd(v.Origen, new List<Vuelo>());
            _adj[v.Origen].Add(v);
        }

        public List<Vuelo> Vecinos(string codigo) =>
            _adj.TryGetValue(codigo, out var lista) ? lista : new List<Vuelo>();

        // ── DIJKSTRA  O((V+E) log V) ────────────────────────────────────────
        public ResultadoRuta Dijkstra(string origen, string destino, Criterio cr)
        {
            var sw = Stopwatch.StartNew();
            var res = new ResultadoRuta();

            var dist  = _ciudades.Keys.ToDictionary(c => c, _ => double.MaxValue);
            var prev  = new Dictionary<string, string?>();
            var visto = new HashSet<string>();

            // Cola de prioridad (SortedSet con clave compuesta para evitar duplicados)
            var pq = new SortedSet<(double d, string nodo)>(
                Comparer<(double, string)>.Create((a, b) =>
                    a.Item1 != b.Item1 ? a.Item1.CompareTo(b.Item1)
                                       : string.Compare(a.Item2, b.Item2, StringComparison.Ordinal)));

            dist[origen] = 0;
            pq.Add((0, origen));
            res.Log.Add($"[INICIO] origen={origen}  dist=0");

            while (pq.Count > 0)
            {
                var (dU, u) = pq.Min;
                pq.Remove(pq.Min);
                if (visto.Contains(u)) continue;
                visto.Add(u);

                var nU = _ciudades.TryGetValue(u, out var cu) ? cu.Nombre : u;
                res.Log.Add($"  Visitar {nU} ({u})  dist_acum={dU:F2}");
                if (u == destino) break;

                foreach (var v in Vecinos(u))
                {
                    if (visto.Contains(v.Destino)) continue;
                    double peso = cr switch
                    {
                        Criterio.Precio  => v.Precio,
                        Criterio.Tiempo  => v.Duracion,
                        _                => 1
                    };
                    double nd = dist[u] + peso;
                    if (nd < dist[v.Destino])
                    {
                        dist[v.Destino] = nd;
                        prev[v.Destino] = u;
                        pq.Add((nd, v.Destino));
                        var nD = _ciudades.TryGetValue(v.Destino, out var cd) ? cd.Nombre : v.Destino;
                        res.Log.Add($"    Relajar {nU}→{nD}  nuevo_dist={nd:F2}");
                    }
                }
            }

            sw.Stop();
            res.EjecucionMs = sw.Elapsed.TotalMilliseconds;

            if (dist[destino] == double.MaxValue) { res.Encontrado = false; return res; }

            // Reconstruir camino
            var camino = new List<string>();
            var c = destino;
            while (c != null)
            {
                camino.Insert(0, c);
                if (!prev.TryGetValue(c, out var next)) break;
                c = next;
            }
            res.Camino    = camino;
            res.CostoTotal = dist[destino];
            res.Encontrado = true;

            for (int i = 0; i < camino.Count - 1; i++)
            {
                var tramo = Vecinos(camino[i]).FirstOrDefault(v => v.Destino == camino[i + 1]);
                if (tramo != null) { res.Tramos.Add(tramo); res.TiempoTotal += tramo.Duracion; }
            }
            return res;
        }

        // ── MÉTRICAS DE CENTRALIDAD ─────────────────────────────────────────
        public Dictionary<string, int> GradoEntrada()
        {
            var g = _ciudades.Keys.ToDictionary(c => c, _ => 0);
            foreach (var v in TodosVuelos) g[v.Destino]++;
            return g;
        }
        public Dictionary<string, int> GradoSalida() =>
            _adj.ToDictionary(kv => kv.Key, kv => kv.Value.Count);

        public Dictionary<string, int> Betweenness()
        {
            var btw = _ciudades.Keys.ToDictionary(c => c, _ => 0);
            var cs  = _ciudades.Keys.ToList();
            foreach (var s in cs)
                foreach (var t in cs)
                {
                    if (s == t) continue;
                    var r = Dijkstra(s, t, Criterio.Escalas);
                    if (r.Encontrado && r.Camino.Count > 2)
                        foreach (var n in r.Camino.Skip(1).SkipLast(1)) btw[n]++;
                }
            return btw;
        }
    }

    // ── BASE DE DATOS: simula lectura de archivo .txt ───────────────────────
    static class BaseDatos
    {
        const string CIUDADES_TXT = @"UIO,Quito,true
GYE,Guayaquil,false
BOG,Bogotá,true
LIM,Lima,true
SCL,Santiago,false
MIA,Miami,true
MEX,Ciudad de Mexico,false
MAD,Madrid,true
GRU,Sao Paulo,true
EZE,Buenos Aires,false";

        const string VUELOS_TXT = @"VH001,UIO,BOG,85,1.5,Avianca
VH002,UIO,GYE,45,0.5,LATAM
VH003,UIO,LIM,120,2.5,LATAM
VH004,UIO,MIA,320,5.5,American
VH005,GYE,BOG,110,2.0,Avianca
VH006,GYE,LIM,130,2.5,LATAM
VH007,GYE,MIA,290,5.0,Copa
VH008,BOG,MIA,210,3.5,Copa
VH009,BOG,MEX,280,4.0,Avianca
VH010,BOG,MAD,550,9.5,Iberia
VH011,BOG,GRU,380,6.5,Avianca
VH012,LIM,SCL,160,3.5,LATAM
VH013,LIM,GRU,340,6.0,LATAM
VH014,LIM,MIA,350,6.0,American
VH015,SCL,GRU,280,4.5,LATAM
VH016,SCL,EZE,90,1.5,Aerolineas
VH017,MIA,MAD,480,8.5,Iberia
VH018,MIA,MEX,190,3.0,American
VH019,MEX,MAD,520,10.0,Iberia
VH020,GRU,EZE,110,2.5,Aerolineas
VH021,GRU,MAD,620,11.0,Iberia
VH022,EZE,MAD,580,12.0,Aerolineas";

        public static GrafoVuelos Cargar()
        {
            var g = new GrafoVuelos();
            UI.Dim("  [DB] Leyendo ciudades.txt (simulado)...");
            foreach (var l in CIUDADES_TXT.Split('\n'))
            {
                var p = l.Trim().Split(',');
                g.AgregarCiudad(new Ciudad { Codigo=p[0], Nombre=p[1], EsHub=bool.Parse(p[2]) });
            }
            UI.Dim("  [DB] Leyendo vuelos.txt (simulado)...");
            foreach (var l in VUELOS_TXT.Split('\n'))
            {
                var p = l.Trim().Split(',');
                g.AgregarVuelo(new Vuelo { Numero=p[0], Origen=p[1], Destino=p[2],
                    Precio=double.Parse(p[3]), Duracion=double.Parse(p[4]), Aerolinea=p[5] });
            }
            UI.Ok($"  [DB] {g.NumCiudades} ciudades | {g.NumVuelos} rutas cargadas.\n");
            return g;
        }
    }

    // ── UI CONSOLA ──────────────────────────────────────────────────────────
    static class UI
    {
        const int W = 68;
        public static void Titulo(string t)
        {
            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.WriteLine("╔" + new string('═', W-2) + "╗");
            Console.WriteLine("║" + t.PadLeft((W-2+t.Length)/2).PadRight(W-2) + "║");
            Console.WriteLine("╚" + new string('═', W-2) + "╝");
            Console.ResetColor();
        }
        public static void Seccion(string t)
        {
            Console.ForegroundColor = ConsoleColor.Yellow;
            Console.WriteLine("\n  ── " + t + " " + new string('─', Math.Max(0, W-t.Length-8)));
            Console.ResetColor();
        }
        public static void Ok(string m)   { Console.ForegroundColor = ConsoleColor.Green;    Console.WriteLine(m); Console.ResetColor(); }
        public static void Info(string m) { Console.ForegroundColor = ConsoleColor.White;    Console.WriteLine(m); Console.ResetColor(); }
        public static void Dim(string m)  { Console.ForegroundColor = ConsoleColor.DarkGray; Console.WriteLine(m); Console.ResetColor(); }
        public static void Warn(string m) { Console.ForegroundColor = ConsoleColor.Red;      Console.WriteLine(m); Console.ResetColor(); }
        public static void Sep()          { Dim("  " + new string('─', W-4)); }

        public static string Leer(string prompt)
        {
            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.Write("  " + prompt + " > ");
            Console.ResetColor();
            return Console.ReadLine()?.Trim().ToUpper() ?? "";
        }

        public static void MostrarResultado(ResultadoRuta r, GrafoVuelos g, bool log, Criterio cr)
        {
            if (!r.Encontrado) { Warn("  ✗ No existe ruta entre esas ciudades."); return; }
            Seccion("Ruta óptima");
            var ruta = string.Join(" → ", r.Camino.Select(c =>
                g.Ciudades.TryGetValue(c, out var cv) ? cv.Nombre : c));
            Ok("  " + ruta);
            Console.WriteLine();
            foreach (var v in r.Tramos)
            {
                var o = g.Ciudades.TryGetValue(v.Origen,  out var co) ? co.Nombre : v.Origen;
                var d = g.Ciudades.TryGetValue(v.Destino, out var cd) ? cd.Nombre : v.Destino;
                Info($"    {v.Numero}  {o,-20} → {d,-20}  ${v.Precio,5:F0}  {v.Duracion:F1}h  {v.Aerolinea}");
            }
            Sep();
            Console.ForegroundColor = ConsoleColor.Green;
            if (cr == Criterio.Precio)
                Console.WriteLine($"  TOTAL: ${r.CostoTotal:F0} USD | {r.TiempoTotal:F1} h | {Math.Max(0, r.Camino.Count-2)} escala(s)");
            else if (cr == Criterio.Tiempo)
                Console.WriteLine($"  TOTAL: {r.CostoTotal:F1} h | {Math.Max(0, r.Camino.Count-2)} escala(s)");
            else if (cr == Criterio.Escalas)
                Console.WriteLine($"  TOTAL: {(int)r.CostoTotal - 1} escala(s) | {r.TiempoTotal:F1} h");
            Console.ResetColor();
            Dim($"  Dijkstra: {r.EjecucionMs:F4} ms  |  O((V+E) log V)  V={g.NumCiudades} E={g.NumVuelos}");
            if (log) { Seccion("Traza Dijkstra"); foreach (var l in r.Log) Dim("  " + l); }
        }

        public static void MostrarTabla(GrafoVuelos g)
        {
            Seccion("Todos los vuelos disponibles");
            Console.ForegroundColor = ConsoleColor.DarkCyan;
            Console.WriteLine($"  {"Nro",-7}{"Origen",-22}{"Destino",-22}{"Precio",8}{"Dur.",7}{"Aerolínea"}");
            Sep();
            Console.ResetColor();
            foreach (var v in g.TodosVuelos.OrderBy(x => x.Precio))
            {
                var o = g.Ciudades.TryGetValue(v.Origen,  out var co) ? co.Nombre : v.Origen;
                var d = g.Ciudades.TryGetValue(v.Destino, out var cd) ? cd.Nombre : v.Destino;
                Console.ForegroundColor = v.Precio < 200 ? ConsoleColor.Green
                                        : v.Precio < 400 ? ConsoleColor.Yellow : ConsoleColor.Red;
                Console.WriteLine($"  {v.Numero,-7}{o,-22}{d,-22}${v.Precio,6:F0}{v.Duracion,6:F1}h  {v.Aerolinea}");
            }
            Console.ResetColor();
            Dim("  Verde < $200  |  Amarillo < $400  |  Rojo >= $400");
        }

        public static void MostrarCentralidad(GrafoVuelos g)
        {
            Seccion("Métricas de centralidad — Grado");
            var inD  = g.GradoEntrada();
            var outD = g.GradoSalida();
            Console.ForegroundColor = ConsoleColor.DarkCyan;
            Console.WriteLine($"  {"Ciudad",-22}{"In-deg",8}{"Out-deg",9}{"Total",7}  Clasificación");
            Sep();
            Console.ResetColor();
            foreach (var kv in inD.OrderByDescending(x => x.Value + outD[x.Key]))
            {
                var nombre = g.Ciudades.TryGetValue(kv.Key, out var c) ? c.Nombre : kv.Key;
                int tot = kv.Value + outD[kv.Key];
                var tipo = tot >= 10 ? "Hub principal" : tot >= 6 ? "Nodo intermedio" : "Nodo periférico";
                Console.ForegroundColor = tot >= 10 ? ConsoleColor.Cyan : tot >= 6 ? ConsoleColor.Yellow : ConsoleColor.DarkGray;
                Console.WriteLine($"  {nombre,-22}{kv.Value,8}{outD[kv.Key],9}{tot,7}  {tipo}");
            }
            Console.ResetColor();

            Seccion("Betweenness centrality (calculando...)");
            var btw = g.Betweenness();
            Console.ForegroundColor = ConsoleColor.DarkCyan;
            Console.WriteLine($"  {"Ciudad",-22}{"Betweenness",12}");
            Sep(); Console.ResetColor();
            foreach (var kv in btw.OrderByDescending(x => x.Value))
            {
                var nombre = g.Ciudades.TryGetValue(kv.Key, out var c) ? c.Nombre : kv.Key;
                Console.ForegroundColor = kv.Value > 20 ? ConsoleColor.Cyan : ConsoleColor.White;
                Console.WriteLine($"  {nombre,-22}{kv.Value,12}");
            }
            Console.ResetColor();
        }

        public static void MostrarAnalisis(GrafoVuelos g)
        {
            Seccion("Análisis de estructura");
            var filas = new (string, string)[]
            {
                ("Estructura","Grafo dirigido ponderado (Digraph)"),
                ("Representación","Lista de adyacencia  Dictionary<string,List<Vuelo>>"),
                ("Vértices V", g.NumCiudades.ToString()),
                ("Aristas E",  g.NumVuelos.ToString()),
                ("Densidad",   $"{(double)g.NumVuelos/(g.NumCiudades*(g.NumCiudades-1))*100:F1}%"),
                ("Algoritmo","Dijkstra + SortedSet como min-heap"),
                ("Complejidad tiempo","O((V + E) log V)"),
                ("Complejidad espacio","O(V + E)"),
                ("Ventaja","Ruta mínima garantizada, eficiente en grafos dispersos"),
                ("Limitación","No soporta pesos negativos (alternativa: Bellman-Ford)"),
                ("Agente IA","Claude Sonnet 4.6  —  ~80% del código asistido"),
            };
            Console.ForegroundColor = ConsoleColor.DarkCyan;
            foreach (var (k, v) in filas)
                Console.WriteLine($"  {k,-24} {v}");
            Console.ResetColor();

            Seccion("Benchmark Dijkstra");
            Console.ForegroundColor = ConsoleColor.DarkCyan;
            Console.WriteLine($"  {"Caso",-16}{"Ruta óptima",-36}{"Costo",10}{"ms",12}");
            Sep(); Console.ResetColor();
            foreach (var (o, d, cr) in new[]{
                ("UIO","MAD",Criterio.Precio), ("GYE","EZE",Criterio.Precio),
                ("SCL","BOG",Criterio.Tiempo), ("MIA","LIM",Criterio.Escalas) })
            {
                var r   = g.Dijkstra(o, d, cr);
                var ruta = r.Encontrado ? string.Join("→", r.Camino) : "Sin ruta";
                var cost = cr == Criterio.Precio ? $"${r.CostoTotal:F0}"
                         : cr == Criterio.Tiempo ? $"{r.CostoTotal:F1}h" : $"{(int)r.CostoTotal - 1}esc";
                Console.WriteLine($"  {o}→{d,-12}{ruta,-36}{cost,10}{r.EjecucionMs,12:F4}");
            }
        }
    }

    // ── PROGRAMA PRINCIPAL ──────────────────────────────────────────────────
    class Program
    {
        static GrafoVuelos? _g;

        static void Main()
        {
            Console.OutputEncoding = Encoding.UTF8;
            Console.Clear();
            UI.Titulo("  SISTEMA DE VUELOS BARATOS  —  Dijkstra  C#  .NET 8  ");
            Console.WriteLine("  Grafo Dirigido Ponderado  |  Lista de adyacencia\n");
            _g = BaseDatos.Cargar();

            bool salir = false;
            while (!salir)
            {
                Menu();
                switch (UI.Leer("Opción"))
                {
                    case "1": Buscar();                      break;
                    case "2": UI.MostrarTabla(_g!);           break;
                    case "3": UI.MostrarCentralidad(_g!);     break;
                    case "4": UI.MostrarAnalisis(_g!);        break;
                    case "5": salir = true;                  break;
                    default:  UI.Warn("  Opción no válida."); break;
                }
                if (!salir) { Console.Write("\n  [ENTER para continuar]"); Console.ReadLine(); Console.Clear(); }
            }
            UI.Ok("\n  ¡Hasta pronto!\n");
        }

        static void Menu()
        {
            UI.Titulo("  MENÚ PRINCIPAL  ");
            UI.Info("   [1]  Buscar ruta óptima (Dijkstra)");
            UI.Info("   [2]  Reportería — todos los vuelos");
            UI.Info("   [3]  Métricas de centralidad del grafo");
            UI.Info("   [4]  Análisis de estructura + Benchmark");
            UI.Info("   [5]  Salir");
        }

        static void Buscar()
        {
            UI.Seccion("Ciudades disponibles");
            foreach (var kv in _g!.Ciudades.OrderBy(x => x.Key))
                UI.Info($"   {kv.Key}  {kv.Value.Nombre}" + (kv.Value.EsHub ? "  [HUB]" : ""));

            var o = UI.Leer("Código ORIGEN  (ej: UIO)");
            var d = UI.Leer("Código DESTINO (ej: MAD)");
            if (!_g!.Ciudades.ContainsKey(o) || !_g!.Ciudades.ContainsKey(d))
                { UI.Warn("  Código no válido."); return; }
            if (o == d) { UI.Warn("  Origen y destino deben ser distintos."); return; }

            UI.Info("\n  Criterio: [1] Menor precio   [2] Menor tiempo   [3] Menos escalas");
            var cr = UI.Leer("Criterio") switch { "2" => Criterio.Tiempo, "3" => Criterio.Escalas, _ => Criterio.Precio };
            var log = UI.Leer("¿Mostrar traza Dijkstra? [S/N]").StartsWith("S");

            UI.MostrarResultado(_g!.Dijkstra(o, d, cr), _g!, log, cr);
        }
    }
}