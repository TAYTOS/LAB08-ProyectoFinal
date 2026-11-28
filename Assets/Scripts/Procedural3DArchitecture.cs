using System.Collections.Generic;
using UnityEngine;

public enum Arquitectura3DTipo
{
    Ninguno,
    DesfiladeroConPuentes,
    PlataformasYRampas,
    Completo3D,          // Desfiladero + Puentes + Plataformas elevadas + Rampas
    PitRoom,             // Imagen 4: Sala de Fosas y Celosía de Salto (Pasarelas sobre abismo)
    AtrioVertical,       // Imagen 5: Gran Atrio Interior de varios pisos con fachadas de ventanas
    MezzanineCounters    // Imagen 3: Mostradores, muretes bajos para saltar y desniveles
}

public class InfoHabitacion3D
{
    public ProceduralLevelGenerator.BSPNode node;
    public Arquitectura3DTipo tipo = Arquitectura3DTipo.Ninguno;
    public bool corteHorizontal = false;
    public int canalInicio = 0;
    public int canalFin = 0;
    public List<int> posicionesPuentes = new List<int>();
    public RectInt areaPlataforma;
    public float alturaPlataforma = 2.6f;
    public float profundidadDesfiladero = 3.8f;
    public float alturaAtrio = 16f;
}

public static class Procedural3DArchitecture
{
    private static Material matMetal;
    private static Material matRampa;
    private static Material matDesfiladero;
    private static Material matPuente;

    public static void CargarMateriales()
    {
        if (matMetal == null) matMetal = Resources.Load<Material>("Materials/Arquitectura3D_Metal") ?? CargarMaterialPorRuta("Assets/Materials/Arquitectura3D_Metal.mat");
        if (matRampa == null) matRampa = Resources.Load<Material>("Materials/Arquitectura3D_Rampa") ?? CargarMaterialPorRuta("Assets/Materials/Arquitectura3D_Rampa.mat");
        if (matDesfiladero == null) matDesfiladero = Resources.Load<Material>("Materials/Arquitectura3D_Desfiladero") ?? CargarMaterialPorRuta("Assets/Materials/Arquitectura3D_Desfiladero.mat");
        if (matPuente == null) matPuente = Resources.Load<Material>("Materials/Arquitectura3D_Puente") ?? CargarMaterialPorRuta("Assets/Materials/Arquitectura3D_Puente.mat");
    }

    private static Material CargarMaterialPorRuta(string ruta)
    {
#if UNITY_EDITOR
        return UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(ruta);
#else
        return null;
#endif
    }

    public static List<InfoHabitacion3D> PlanificarHabitaciones3D(
        ProceduralLevelGenerator generator,
        List<ProceduralLevelGenerator.BSPNode> leafNodes,
        ProceduralLevelGenerator.CellType[,] grid,
        ProceduralLevelGenerator.BSPNode startRoom,
        ProceduralLevelGenerator.BSPNode endRoom,
        float probabilidad = 0.15f,
        int minimoGarantizado = 0)
    {
        CargarMateriales();
        List<InfoHabitacion3D> plan = new List<InfoHabitacion3D>();

        // 1. Filtrar habitaciones candidatas válidas (mínimo 4x4 celdas)
        List<ProceduralLevelGenerator.BSPNode> candidatos = new List<ProceduralLevelGenerator.BSPNode>();
        foreach (var node in leafNodes)
        {
            if (node == null || node == startRoom || node == endRoom || node.archetype == RoomArchetype.SafeRoom)
                continue;

            RectInt r = node.room;
            if (r.width >= 4 && r.height >= 4)
            {
                candidatos.Add(node);
            }
        }

        if (candidatos.Count == 0)
        {
            Debug.LogWarning("[Arquitectura 3D] No se encontraron habitaciones con tamaño suficiente (>= 4x4) para arquitectura 3D.");
            return plan;
        }

        // 2. Ordenar candidatos: habitaciones batofóbicas y de mayor superficie primero
        candidatos.Sort((a, b) =>
        {
            int scoreA = (a.archetype == RoomArchetype.Batophobic ? 600 : 0) + (a.room.width * a.room.height);
            int scoreB = (b.archetype == RoomArchetype.Batophobic ? 600 : 0) + (b.room.width * b.room.height);
            return scoreB.CompareTo(scoreA);
        });

        int habitacionesCon3D = 0;
        int maxHabitaciones3D = Mathf.Max(minimoGarantizado, Mathf.CeilToInt(candidatos.Count * probabilidad));

        bool pitRoomAsignado = false;
        bool atrioAsignado = false;
        bool counterAsignado = false;

        for (int i = 0; i < candidatos.Count; i++)
        {
            var node = candidatos[i];
            RectInt r = node.room;

            bool forzar = (habitacionesCon3D < minimoGarantizado);
            if (!forzar && Random.value > probabilidad)
                continue;

            if (habitacionesCon3D >= maxHabitaciones3D)
                break;

            InfoHabitacion3D info = new InfoHabitacion3D { node = node };
            bool esBatofobica = node.archetype == RoomArchetype.Batophobic || node.roomHeight >= 5f;

            // Seleccionar tipo de arquitectura 3D según tamaño y estética (acentos sutiles sin saturar el nivel)
            if (!atrioAsignado && esBatofobica && r.width >= 8 && r.height >= 8)
            {
                info.tipo = Arquitectura3DTipo.AtrioVertical;
                atrioAsignado = true;
            }
            else if (!pitRoomAsignado && r.width >= 7 && r.height >= 7)
            {
                info.tipo = Arquitectura3DTipo.PitRoom;
                pitRoomAsignado = true;
            }
            else if (!counterAsignado && r.width >= 6 && r.height >= 6)
            {
                info.tipo = Arquitectura3DTipo.MezzanineCounters;
                counterAsignado = true;
            }
            else
            {
                // La gran mayoría de habitaciones deben ser salas y corredores planos y limpios tipo Backrooms (sin plataformas invasivas)
                info.tipo = Arquitectura3DTipo.Ninguno;
            }

            // Planificar Desfiladero y Puentes
            if (info.tipo == Arquitectura3DTipo.DesfiladeroConPuentes || info.tipo == Arquitectura3DTipo.Completo3D)
            {
                info.corteHorizontal = (r.width >= r.height);
                int anchoCanal = (Mathf.Min(r.width, r.height) >= 6) ? 2 : 1;

                if (info.corteHorizontal)
                {
                    int centroZ = r.y + (r.height / 2);
                    info.canalInicio = Mathf.Clamp(centroZ, r.y + 1, r.y + r.height - 2);
                    info.canalFin = Mathf.Clamp(info.canalInicio + anchoCanal - 1, r.y + 1, r.y + r.height - 2);

                    for (int x = r.x + 1; x < r.x + r.width - 1; x++)
                    {
                        for (int z = info.canalInicio; z <= info.canalFin; z++)
                        {
                            if (grid[x, z] == ProceduralLevelGenerator.CellType.Floor)
                                grid[x, z] = ProceduralLevelGenerator.CellType.Chasm;
                        }
                    }

                    int puente1 = r.x + (r.width / 2);
                    info.posicionesPuentes.Add(puente1);
                    if (r.width >= 7)
                    {
                        info.posicionesPuentes.Clear();
                        info.posicionesPuentes.Add(r.x + 2);
                        info.posicionesPuentes.Add(r.x + r.width - 3);
                    }

                    foreach (int px in info.posicionesPuentes)
                    {
                        for (int z = info.canalInicio; z <= info.canalFin; z++)
                            grid[px, z] = ProceduralLevelGenerator.CellType.Bridge;
                    }
                }
                else
                {
                    int centroX = r.x + (r.width / 2);
                    info.canalInicio = Mathf.Clamp(centroX, r.x + 1, r.x + r.width - 2);
                    info.canalFin = Mathf.Clamp(info.canalInicio + anchoCanal - 1, r.x + 1, r.x + r.width - 2);

                    for (int z = r.y + 1; z < r.y + r.height - 1; z++)
                    {
                        for (int x = info.canalInicio; x <= info.canalFin; x++)
                        {
                            if (grid[x, z] == ProceduralLevelGenerator.CellType.Floor)
                                grid[x, z] = ProceduralLevelGenerator.CellType.Chasm;
                        }
                    }

                    int puente1 = r.y + (r.height / 2);
                    info.posicionesPuentes.Add(puente1);
                    if (r.height >= 7)
                    {
                        info.posicionesPuentes.Clear();
                        info.posicionesPuentes.Add(r.y + 2);
                        info.posicionesPuentes.Add(r.y + r.height - 3);
                    }

                    foreach (int pz in info.posicionesPuentes)
                    {
                        for (int x = info.canalInicio; x <= info.canalFin; x++)
                            grid[x, pz] = ProceduralLevelGenerator.CellType.Bridge;
                    }
                }
            }

            // Planificar Pit Room (Celosía de pasarelas y fosas de salto)
            if (info.tipo == Arquitectura3DTipo.PitRoom)
            {
                info.profundidadDesfiladero = 4.0f;
                for (int x = r.x + 1; x < r.x + r.width - 1; x++)
                {
                    for (int z = r.y + 1; z < r.y + r.height - 1; z++)
                    {
                        // Pasarelas cada 3 celdas; los huecos intermedios de 2x2 son abismos
                        bool esPasarela = ((x - r.x) % 3 == 0 || (z - r.y) % 3 == 0 || x == r.x + 1 || x == r.x + r.width - 2 || z == r.y + 1 || z == r.y + r.height - 2);
                        if (!esPasarela)
                        {
                            if (grid[x, z] == ProceduralLevelGenerator.CellType.Floor)
                                grid[x, z] = ProceduralLevelGenerator.CellType.Chasm;
                        }
                        else
                        {
                            grid[x, z] = ProceduralLevelGenerator.CellType.Bridge;
                        }
                    }
                }
            }

            // Planificar Plataforma y Rampa
            if (info.tipo == Arquitectura3DTipo.PlataformasYRampas || info.tipo == Arquitectura3DTipo.Completo3D || info.tipo == Arquitectura3DTipo.MezzanineCounters)
            {
                int platW = Mathf.Clamp(r.width / 2, 2, 4);
                int platH = Mathf.Clamp(r.height / 2, 2, 4);
                int platX = r.x + 1;
                int platZ = r.y + 1;

                if (info.tipo == Arquitectura3DTipo.Completo3D)
                {
                    if (info.corteHorizontal)
                        platZ = Mathf.Min(r.y + r.height - platH - 1, info.canalFin + 1);
                    else
                        platX = Mathf.Min(r.x + r.width - platW - 1, info.canalFin + 1);
                }

                info.areaPlataforma = new RectInt(platX, platZ, platW, platH);
                info.alturaPlataforma = (info.tipo == Arquitectura3DTipo.MezzanineCounters) ? 1.4f : Mathf.Clamp(node.roomHeight * 0.45f, 2.2f, 3.5f);
            }

            // Planificar Atrio Vertical
            if (info.tipo == Arquitectura3DTipo.AtrioVertical)
            {
                info.alturaAtrio = Mathf.Clamp(node.roomHeight * 2.2f, 14f, generator.maxLevelHeight);
                node.roomHeight = info.alturaAtrio; // Elevar el techo
            }

            plan.Add(info);
            habitacionesCon3D++;
        }

        Debug.Log($"<b>[Arquitectura 3D]</b> {plan.Count} habitaciones 3D planificadas (Pit Rooms, Atrios, Desfiladeros, Puentes, Plataformas y Mostradores).");
        return plan;
    }

    public static void ConstruirGeometria3D(
        ProceduralLevelGenerator generator,
        List<InfoHabitacion3D> plan3D,
        ProceduralLevelGenerator.CellType[,] grid,
        Transform levelParent)
    {
        CargarMateriales();

        foreach (var info in plan3D)
        {
            Transform parentStatic = info.node.staticContainer != null ? info.node.staticContainer.transform : levelParent;
            Transform parentDynamic = info.node.dynamicContainer != null ? info.node.dynamicContainer.transform : levelParent;

            if (info.tipo == Arquitectura3DTipo.DesfiladeroConPuentes || info.tipo == Arquitectura3DTipo.Completo3D)
            {
                ConstruirDesfiladeroFisico(generator, info, grid, parentStatic, parentDynamic);
            }

            if (info.tipo == Arquitectura3DTipo.PlataformasYRampas || info.tipo == Arquitectura3DTipo.Completo3D)
            {
                ConstruirPlataformaYRampasFisicas(generator, info, grid, parentStatic, parentDynamic);
            }

            if (info.tipo == Arquitectura3DTipo.PitRoom)
            {
                ConstruirPitRoomFisico(generator, info, grid, parentStatic, parentDynamic);
            }

            if (info.tipo == Arquitectura3DTipo.AtrioVertical)
            {
                ConstruirAtrioVerticalFisico(generator, info, grid, parentStatic, parentDynamic);
            }

            if (info.tipo == Arquitectura3DTipo.MezzanineCounters)
            {
                ConstruirMezzanineCountersFisico(generator, info, grid, parentStatic, parentDynamic);
            }
        }

        Debug.Log($"<b>[Arquitectura 3D]</b> Geometría 3D construida exitosamente en {plan3D.Count} habitaciones.");
    }

    /// <summary>
    /// Construye la emblemática Sala de Fosas (Pit Room - Imagen 4).
    /// El piso está compuesto por una celosía de vigas/pasarelas elevadas con fosas profundas entre ellas.
    /// El jugador puede cruzar corriendo por las pasarelas o saltar de viga en viga. Si cae, hay un fondo con rampa de retorno.
    /// </summary>
    private static void ConstruirPitRoomFisico(
        ProceduralLevelGenerator generator,
        InfoHabitacion3D info,
        ProceduralLevelGenerator.CellType[,] grid,
        Transform parentStatic,
        Transform parentDynamic)
    {
        float cellSize = generator.cellSize;
        RectInt r = info.node.room;
        float upperFloorY = info.node.floorElevation;

        // El suelo inferior corresponde a la capa (layer) inferior del nivel
        float caidaLayer = (info.node.layerIndex > 0)
            ? generator.layerHeight
            : Mathf.Max(3.8f, info.profundidadDesfiladero);
        float lowerFloorY = upperFloorY - caidaLayer;

        GameObject pitGroup = new GameObject("PitRoom_Celosia_3D");
        pitGroup.transform.SetParent(parentStatic);
        pitGroup.isStatic = true;

        // 1. Suelo continuo en el fondo del foso (Capa / Layer Inferior)
        // Cubre TODA la superficie de la habitación con colisiones sólidas para que al caerse el jugador SIEMPRE aterrice en suelo transitable
        for (int x = r.x; x < r.x + r.width; x++)
        {
            for (int z = r.y; z < r.y + r.height; z++)
            {
                Vector3 posFondo = new Vector3(x * cellSize, lowerFloorY - 0.5f, z * cellSize);
                GameObject floorBottom = GameObject.CreatePrimitive(PrimitiveType.Cube);
                floorBottom.name = $"Suelo_LayerInferior_Pit_{x}_{z}";
                floorBottom.transform.position = posFondo;
                floorBottom.transform.localScale = new Vector3(cellSize, 1f, cellSize);
                floorBottom.transform.SetParent(pitGroup.transform);
                floorBottom.isStatic = true;
                floorBottom.layer = 6;
                if (matDesfiladero != null) floorBottom.GetComponent<Renderer>().sharedMaterial = matDesfiladero;
            }
        }

        // 1.5. Paredes perimetrales de contención del foso (de lowerFloorY hasta upperFloorY)
        // Cierran herméticamente el fondo de la habitación para que el jugador nunca caiga al vacío por los costados
        float hMuroFoso = caidaLayer;
        float yCentroMuroFoso = lowerFloorY + (hMuroFoso * 0.5f);

        // Muros Sur y Norte del foso
        for (int x = r.x; x < r.x + r.width; x++)
        {
            Vector3 posSur = new Vector3(x * cellSize, yCentroMuroFoso, (r.y - 0.5f) * cellSize);
            GameObject muroSur = GameObject.CreatePrimitive(PrimitiveType.Cube);
            muroSur.name = $"ParedFoso_Sur_{x}";
            muroSur.transform.position = posSur;
            muroSur.transform.localScale = new Vector3(cellSize, hMuroFoso, 0.4f);
            muroSur.transform.SetParent(pitGroup.transform);
            muroSur.isStatic = true;
            muroSur.layer = 6;
            if (matMetal != null) muroSur.GetComponent<Renderer>().sharedMaterial = matMetal;

            Vector3 posNorte = new Vector3(x * cellSize, yCentroMuroFoso, (r.y + r.height - 0.5f) * cellSize);
            GameObject muroNorte = GameObject.CreatePrimitive(PrimitiveType.Cube);
            muroNorte.name = $"ParedFoso_Norte_{x}";
            muroNorte.transform.position = posNorte;
            muroNorte.transform.localScale = new Vector3(cellSize, hMuroFoso, 0.4f);
            muroNorte.transform.SetParent(pitGroup.transform);
            muroNorte.isStatic = true;
            muroNorte.layer = 6;
            if (matMetal != null) muroNorte.GetComponent<Renderer>().sharedMaterial = matMetal;
        }

        // Muros Oeste y Este del foso
        for (int z = r.y; z < r.y + r.height; z++)
        {
            Vector3 posOeste = new Vector3((r.x - 0.5f) * cellSize, yCentroMuroFoso, z * cellSize);
            GameObject muroOeste = GameObject.CreatePrimitive(PrimitiveType.Cube);
            muroOeste.name = $"ParedFoso_Oeste_{z}";
            muroOeste.transform.position = posOeste;
            muroOeste.transform.localScale = new Vector3(0.4f, hMuroFoso, cellSize);
            muroOeste.transform.SetParent(pitGroup.transform);
            muroOeste.isStatic = true;
            muroOeste.layer = 6;
            if (matMetal != null) muroOeste.GetComponent<Renderer>().sharedMaterial = matMetal;

            Vector3 posEste = new Vector3((r.x + r.width - 0.5f) * cellSize, yCentroMuroFoso, z * cellSize);
            GameObject muroEste = GameObject.CreatePrimitive(PrimitiveType.Cube);
            muroEste.name = $"ParedFoso_Este_{z}";
            muroEste.transform.position = posEste;
            muroEste.transform.localScale = new Vector3(0.4f, hMuroFoso, cellSize);
            muroEste.transform.SetParent(pitGroup.transform);
            muroEste.isStatic = true;
            muroEste.layer = 6;
            if (matMetal != null) muroEste.GetComponent<Renderer>().sharedMaterial = matMetal;
        }

        // 2. Pasarelas de la celosía en upperFloorY (tableros para caminar y saltar entre fosas)
        for (int x = r.x; x < r.x + r.width; x++)
        {
            for (int z = r.y; z < r.y + r.height; z++)
            {
                if (grid[x, z] == ProceduralLevelGenerator.CellType.Bridge || grid[x, z] == ProceduralLevelGenerator.CellType.Floor)
                {
                    Vector3 posPasarela = new Vector3(x * cellSize, upperFloorY - 0.12f, z * cellSize);
                    GameObject pasarela = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    pasarela.name = $"Pasarela_Pit_{x}_{z}";
                    pasarela.transform.position = posPasarela;
                    pasarela.transform.localScale = new Vector3(cellSize, 0.24f, cellSize);
                    pasarela.transform.SetParent(pitGroup.transform);
                    pasarela.isStatic = true;
                    pasarela.layer = 6;
                    if (matPuente != null) pasarela.GetComponent<Renderer>().sharedMaterial = matPuente;

                    // Columnas de soporte debajo de los cruces de pasarelas
                    if ((x - r.x) % 3 == 0 && (z - r.y) % 3 == 0)
                    {
                        GameObject pilar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                        pilar.name = $"Pilar_Soporte_{x}_{z}";
                        pilar.transform.position = new Vector3(x * cellSize, lowerFloorY + (caidaLayer * 0.5f), z * cellSize);
                        pilar.transform.localScale = new Vector3(0.55f, caidaLayer, 0.55f);
                        pilar.transform.SetParent(pitGroup.transform);
                        pilar.isStatic = true;
                        pilar.layer = 6;
                        if (matMetal != null) pilar.GetComponent<Renderer>().sharedMaterial = matMetal;
                    }
                }
            }
        }

        // 3. Rampa amplia de regreso desde el layer inferior hasta el nivel superior de pasarelas
        Vector3 rampaFondo = new Vector3((r.x + 1.5f) * cellSize, lowerFloorY + 0.05f, (r.y + 1.5f) * cellSize);
        Vector3 rampaSuperior = rampaFondo + Vector3.forward * (cellSize * 2.2f) + Vector3.up * caidaLayer;
        CrearRampa(pitGroup.transform, rampaFondo, rampaSuperior, 2.0f, matRampa, true);

        // 4. Luz atmosférica tenue en el layer inferior de la fosa
        if (parentDynamic != null)
        {
            GameObject luzPit = new GameObject("Luz_Fondo_Pit");
            luzPit.transform.position = new Vector3((r.x + r.width * 0.5f) * cellSize, lowerFloorY + 2.0f, (r.y + r.height * 0.5f) * cellSize);
            luzPit.transform.SetParent(parentDynamic);

            Light l = luzPit.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(0.95f, 0.65f, 0.25f); // Luz ámbar cálida de fosa / layer inferior
            l.range = Mathf.Max(r.width, r.height) * cellSize * 0.9f;
            l.intensity = 4.0f;
        }
    }

    /// <summary>
    /// Construye el Gran Atrio Interior (Imagen 5 - Nivel 188 / Courtyard).
    /// Un colosal espacio interior vertical de 14m a 20m de altura, con un patio plano abajo
    /// y fachadas verticales donde los rectángulos representan ENTRADAS A OTRAS SALAS.
    /// Si no hay otra sala detrás de ese muro, no se pinta ningún rectángulo.
    /// </summary>
    private static void ConstruirAtrioVerticalFisico(
        ProceduralLevelGenerator generator,
        InfoHabitacion3D info,
        ProceduralLevelGenerator.CellType[,] grid,
        Transform parentStatic,
        Transform parentDynamic)
    {
        float cellSize = generator.cellSize;
        RectInt r = info.node.room;
        float h = info.alturaAtrio;
        float baseElevation = info.node.floorElevation;

        GameObject atrioGroup = new GameObject("Atrio_Vertical_Courtyard_3D");
        atrioGroup.transform.SetParent(parentStatic);
        atrioGroup.isStatic = true;

        Material matMarcoEntrada = matMetal;
        float[] pisosEntradas = { 3.5f, 7.0f, 10.5f, 14.0f };

        // Colocar rectángulos representativos de entradas SOLO donde exista una sala vecina real detrás
        foreach (float alturaRelativaPiso in pisosEntradas)
        {
            if (alturaRelativaPiso >= h - 2f) break;
            float yAbsolutaPiso = baseElevation + alturaRelativaPiso;

            // Fachada Sur (muro en r.y, sala vecina detrás en r.y - 1)
            for (int x = r.x + 1; x < r.x + r.width - 1; x += 2)
            {
                if (HayHabitacionVecina(generator, info.node, x, r.y - 1, yAbsolutaPiso))
                {
                    CrearEntradaSalaInterior(atrioGroup.transform, new Vector3(x * cellSize, yAbsolutaPiso, r.y * cellSize + 0.12f), new Vector3(1.4f, 2.2f, 0.18f), matMarcoEntrada);
                }
            }

            // Fachada Norte (muro en r.y + r.height, sala vecina detrás en r.y + r.height)
            for (int x = r.x + 1; x < r.x + r.width - 1; x += 2)
            {
                if (HayHabitacionVecina(generator, info.node, x, r.y + r.height, yAbsolutaPiso))
                {
                    CrearEntradaSalaInterior(atrioGroup.transform, new Vector3(x * cellSize, yAbsolutaPiso, (r.y + r.height) * cellSize - 0.12f), new Vector3(1.4f, 2.2f, 0.18f), matMarcoEntrada);
                }
            }

            // Fachada Oeste (muro en r.x, sala vecina detrás en r.x - 1)
            for (int z = r.y + 1; z < r.y + r.height - 1; z += 2)
            {
                if (HayHabitacionVecina(generator, info.node, r.x - 1, z, yAbsolutaPiso))
                {
                    CrearEntradaSalaInterior(atrioGroup.transform, new Vector3(r.x * cellSize + 0.12f, yAbsolutaPiso, z * cellSize), new Vector3(0.18f, 2.2f, 1.4f), matMarcoEntrada);
                }
            }

            // Fachada Este (muro en r.x + r.width, sala vecina detrás en r.x + r.width)
            for (int z = r.y + 1; z < r.y + r.height - 1; z += 2)
            {
                if (HayHabitacionVecina(generator, info.node, r.x + r.width, z, yAbsolutaPiso))
                {
                    CrearEntradaSalaInterior(atrioGroup.transform, new Vector3((r.x + r.width) * cellSize - 0.12f, yAbsolutaPiso, z * cellSize), new Vector3(0.18f, 2.2f, 1.4f), matMarcoEntrada);
                }
            }
        }

        // Iluminación central monumental de patio interior
        if (parentDynamic != null)
        {
            GameObject luzAtrio = new GameObject("Luz_Atrio_Courtyard");
            luzAtrio.transform.position = new Vector3((r.x + r.width * 0.5f) * cellSize, baseElevation + h * 0.75f, (r.y + r.height * 0.5f) * cellSize);
            luzAtrio.transform.SetParent(parentDynamic);

            Light l = luzAtrio.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(0.85f, 0.9f, 0.95f); // Luz blanca pálida de atrio
            l.range = h * 1.6f;
            l.intensity = 8.0f;
        }
    }

    private static bool HayHabitacionVecina(
        ProceduralLevelGenerator generator,
        ProceduralLevelGenerator.BSPNode atriumNode,
        int nx, int nz, float yPiso)
    {
        if (generator == null) return false;
        if (nx < 0 || nx >= generator.mapWidth || nz < 0 || nz >= generator.mapDepth)
            return false;

        // Si la celda en la grilla es Empty, definitivamente no hay otra sala
        if (generator.grid[nx, nz] == ProceduralLevelGenerator.CellType.Empty)
            return false;

        // Comprobar a qué habitación pertenece la celda
        ProceduralLevelGenerator.BSPNode vecino = generator.GetNodeForCell(nx, nz);
        if (vecino == null || vecino == atriumNode)
            return false;

        // Comprobar si la sala vecina existe en este nivel vertical o su volumen abarca este piso
        float baseVecino = vecino.floorElevation;
        float techoVecino = baseVecino + vecino.roomHeight;

        if (yPiso >= baseVecino - 0.5f && yPiso <= techoVecino + 0.5f)
            return true;

        if (generator.grid[nx, nz] == ProceduralLevelGenerator.CellType.Floor || generator.grid[nx, nz] == ProceduralLevelGenerator.CellType.Door)
        {
            return Mathf.Abs(baseVecino - yPiso) <= 4.0f;
        }

        return false;
    }

    private static void CrearEntradaSalaInterior(Transform parent, Vector3 pos, Vector3 escala, Material mat)
    {
        GameObject entrada = GameObject.CreatePrimitive(PrimitiveType.Cube);
        entrada.name = "Entrada_Sala_Vecina";
        entrada.transform.position = pos;
        entrada.transform.localScale = escala;
        entrada.transform.SetParent(parent);
        entrada.isStatic = true;
        entrada.layer = 6;
        if (mat != null) entrada.GetComponent<Renderer>().sharedMaterial = mat;

        // Eliminar collider para que los marcos visuales de las entradas no obstaculicen el movimiento
        UnityEngine.Object.Destroy(entrada.GetComponent<Collider>());
    }

    /// <summary>
    /// Construye Mostradores y Mezzanines bajos (Imagen 3 - "¿Entrarías?").
    /// Incorpora muretes bajos (1.1m) sobre los cuales el jugador puede saltar fácilmente con Space,
    /// delimitando mostradores de recepción y desniveles con rampitas.
    /// </summary>
    private static void ConstruirMezzanineCountersFisico(
        ProceduralLevelGenerator generator,
        InfoHabitacion3D info,
        ProceduralLevelGenerator.CellType[,] grid,
        Transform parentStatic,
        Transform parentDynamic)
    {
        float cellSize = generator.cellSize;
        RectInt r = info.node.room;

        GameObject counterGroup = new GameObject("Mezzanine_Counters_3D");
        counterGroup.transform.SetParent(parentStatic);
        counterGroup.isStatic = true;

        // 1. Murete / Mostrador bajo en el centro del cuarto (altura 1.1m - saltable)
        int centroZ = r.y + r.height / 2;
        int pasoApertura = r.x + r.width / 2; // Apertura de paso en el centro

        for (int x = r.x + 1; x < r.x + r.width - 1; x++)
        {
            // Dejar apertura central amplia de 3 celdas (12m) para circulación libre
            if (x >= pasoApertura - 1 && x <= pasoApertura + 1) continue;

            // NUNCA colocar muretes si la celda o sus vecinas son una puerta o acceso
            bool cercaPuerta = false;
            for (int dx = -1; dx <= 1 && !cercaPuerta; dx++)
            {
                for (int dz = -1; dz <= 1; dz++)
                {
                    int nx = x + dx;
                    int nz = centroZ + dz;
                    if (nx >= 0 && nx < generator.mapWidth && nz >= 0 && nz < generator.mapDepth)
                    {
                        if (grid[nx, nz] == ProceduralLevelGenerator.CellType.Door) cercaPuerta = true;
                    }
                }
            }
            if (cercaPuerta) continue;

            Vector3 posMurete = new Vector3(x * cellSize, 0.55f, centroZ * cellSize);
            GameObject murete = GameObject.CreatePrimitive(PrimitiveType.Cube);
            murete.name = $"Murete_Saltable_{x}_{centroZ}";
            murete.transform.position = posMurete;
            murete.transform.localScale = new Vector3(cellSize, 1.1f, 0.35f);
            murete.transform.SetParent(counterGroup.transform);
            murete.isStatic = true;
            murete.layer = 6;
            if (matMetal != null) murete.GetComponent<Renderer>().sharedMaterial = matMetal;

            // Pasamanos / tope superior de madera/metal
            GameObject tope = GameObject.CreatePrimitive(PrimitiveType.Cube);
            tope.name = "Tope_Mostrador";
            tope.transform.position = posMurete + Vector3.up * 0.57f;
            tope.transform.localScale = new Vector3(cellSize, 0.08f, 0.5f);
            tope.transform.SetParent(counterGroup.transform);
            tope.isStatic = true;
            tope.layer = 6;
            if (matPuente != null) tope.GetComponent<Renderer>().sharedMaterial = matPuente;
        }

        // 2. Plataforma semi-elevada (1.3m) detrás del mostrador con rampa de acceso
        RectInt platArea = info.areaPlataforma;
        if (platArea.width >= 2 && platArea.height >= 2)
        {
            float platH = 1.3f;
            Vector3 centroPlat = new Vector3((platArea.x + platArea.width * 0.5f) * cellSize, platH, (platArea.y + platArea.height * 0.5f) * cellSize);
            GameObject losa = GameObject.CreatePrimitive(PrimitiveType.Cube);
            losa.name = "Mezzanine_Losa";
            losa.transform.position = centroPlat;
            losa.transform.localScale = new Vector3(platArea.width * cellSize, 0.2f, platArea.height * cellSize);
            losa.transform.SetParent(counterGroup.transform);
            losa.isStatic = true;
            losa.layer = 6;
            if (matMetal != null) losa.GetComponent<Renderer>().sharedMaterial = matMetal;

            Vector3 finRampa = new Vector3((platArea.x + platArea.width * 0.5f) * cellSize, platH, platArea.y * cellSize);
            Vector3 inicioRampa = finRampa - Vector3.forward * (cellSize * 1.4f) - Vector3.up * platH;
            CrearRampa(counterGroup.transform, inicioRampa, finRampa, 1.6f, matRampa);
        }
    }

    private static void ConstruirDesfiladeroFisico(
        ProceduralLevelGenerator generator,
        InfoHabitacion3D info,
        ProceduralLevelGenerator.CellType[,] grid,
        Transform parentStatic,
        Transform parentDynamic)
    {
        float cellSize = generator.cellSize;
        RectInt r = info.node.room;
        float prof = info.profundidadDesfiladero;

        GameObject chasmGroup = new GameObject("Desfiladero_3D");
        chasmGroup.transform.SetParent(parentStatic);
        chasmGroup.isStatic = true;

        List<Vector2Int> celdasFosa = new List<Vector2Int>();
        List<Vector2Int> celdasPuente = new List<Vector2Int>();

        int xMin = r.x;
        int xMax = r.x + r.width;
        int zMin = r.y;
        int zMax = r.y + r.height;

        for (int x = xMin; x < xMax; x++)
        {
            for (int z = zMin; z < zMax; z++)
            {
                if (grid[x, z] == ProceduralLevelGenerator.CellType.Chasm)
                    celdasFosa.Add(new Vector2Int(x, z));
                else if (grid[x, z] == ProceduralLevelGenerator.CellType.Bridge)
                    celdasPuente.Add(new Vector2Int(x, z));
            }
        }

        // A. Suelo hundido del Desfiladero (con material abismal y colisión)
        foreach (var c in celdasFosa)
        {
            Vector3 posAbismo = new Vector3(c.x * cellSize, -prof, c.y * cellSize);

            GameObject floorBottom = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floorBottom.name = $"Suelo_Fosa_{c.x}_{c.y}";
            floorBottom.transform.position = posAbismo + Vector3.down * 0.5f;
            floorBottom.transform.localScale = new Vector3(cellSize, 1f, cellSize);
            floorBottom.transform.SetParent(chasmGroup.transform);
            floorBottom.isStatic = true;
            floorBottom.layer = 6;

            if (matDesfiladero != null) floorBottom.GetComponent<Renderer>().sharedMaterial = matDesfiladero;
        }

        // B. Paredes Verticales del Desfiladero
        int[][] dirs = { new int[] { 0, 1 }, new int[] { 0, -1 }, new int[] { -1, 0 }, new int[] { 1, 0 } };
        foreach (var c in celdasFosa)
        {
            for (int d = 0; d < 4; d++)
            {
                int nx = c.x + dirs[d][0];
                int nz = c.y + dirs[d][1];

                if (nx >= 0 && nx < generator.mapWidth && nz >= 0 && nz < generator.mapDepth)
                {
                    ProceduralLevelGenerator.CellType vecino = grid[nx, nz];
                    if (vecino == ProceduralLevelGenerator.CellType.Floor || vecino == ProceduralLevelGenerator.CellType.Door)
                    {
                        Vector3 dirVec = new Vector3(dirs[d][0], 0, dirs[d][1]);
                        Vector3 paredPos = new Vector3(c.x * cellSize, -prof * 0.5f, c.y * cellSize) + dirVec * (cellSize * 0.5f);

                        GameObject cliffWall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                        cliffWall.name = $"Pared_Desfiladero_{c.x}_{c.y}";
                        cliffWall.transform.position = paredPos;

                        Vector3 escala = (dirs[d][0] != 0)
                            ? new Vector3(0.2f, prof, cellSize)
                            : new Vector3(cellSize, prof, 0.2f);
                        cliffWall.transform.localScale = escala;
                        cliffWall.transform.SetParent(chasmGroup.transform);
                        cliffWall.isStatic = true;
                        cliffWall.layer = 6;

                        if (matDesfiladero != null) cliffWall.GetComponent<Renderer>().sharedMaterial = matDesfiladero;
                    }
                }
            }
        }

        // C. Puentes Físicos (Tableros, Pilares de soporte y Barandillas)
        GameObject bridgesGroup = new GameObject("Puentes_Sobre_Desfiladero");
        bridgesGroup.transform.SetParent(chasmGroup.transform);
        bridgesGroup.isStatic = true;

        foreach (var c in celdasPuente)
        {
            Vector3 posPuente = new Vector3(c.x * cellSize, 0f, c.y * cellSize);

            GameObject puente = GameObject.CreatePrimitive(PrimitiveType.Cube);
            puente.name = $"Tablero_Puente_{c.x}_{c.y}";
            puente.transform.position = posPuente + Vector3.down * 0.12f;
            puente.transform.localScale = new Vector3(cellSize, 0.24f, cellSize);
            puente.transform.SetParent(bridgesGroup.transform);
            puente.isStatic = true;
            puente.layer = 6;
            if (matPuente != null) puente.GetComponent<Renderer>().sharedMaterial = matPuente;

            GameObject pilar = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pilar.name = "Pilar_Puente";
            pilar.transform.position = posPuente + Vector3.down * (prof * 0.5f);
            pilar.transform.localScale = new Vector3(0.35f, prof * 0.5f, 0.35f);
            pilar.transform.SetParent(bridgesGroup.transform);
            pilar.isStatic = true;
            pilar.layer = 6;
            if (matMetal != null) pilar.GetComponent<Renderer>().sharedMaterial = matMetal;

            for (int d = 0; d < 4; d++)
            {
                int nx = c.x + dirs[d][0];
                int nz = c.y + dirs[d][1];
                if (nx >= 0 && nx < generator.mapWidth && nz >= 0 && nz < generator.mapDepth)
                {
                    if (grid[nx, nz] == ProceduralLevelGenerator.CellType.Chasm)
                    {
                        Vector3 dirVec = new Vector3(dirs[d][0], 0, dirs[d][1]);
                        Vector3 railPos = posPuente + dirVec * (cellSize * 0.46f) + Vector3.up * 0.45f;
                        CrearBarandilla(bridgesGroup.transform, railPos, dirs[d][0] != 0, cellSize);
                    }
                }
            }
        }

        // D. Rampa de Acceso al fondo del Desfiladero
        if (celdasFosa.Count > 0)
        {
            Vector2Int cFosa = celdasFosa[0];
            Vector3 pBaja = new Vector3(cFosa.x * cellSize, -prof + 0.05f, cFosa.y * cellSize);
            Vector3 dirRampa = info.corteHorizontal ? Vector3.right : Vector3.forward;
            Vector3 pAlta = pBaja + dirRampa * (cellSize * 1.5f) + Vector3.up * prof;
            CrearRampa(chasmGroup.transform, pBaja, pAlta, 1.4f, matRampa);
        }

        // E. Plataforma de Salto (Pilar de salto en medio del abismo)
        if (celdasFosa.Count >= 3)
        {
            Vector2Int cMedio = celdasFosa[celdasFosa.Count / 2];
            Vector3 posPilar = new Vector3(cMedio.x * cellSize, -0.2f, cMedio.y * cellSize);

            GameObject pilarSalto = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pilarSalto.name = "Plataforma_Salto_Pilar";
            pilarSalto.transform.position = posPilar + Vector3.down * (prof * 0.5f);
            pilarSalto.transform.localScale = new Vector3(1.2f, prof * 0.5f, 1.2f);
            pilarSalto.transform.SetParent(chasmGroup.transform);
            pilarSalto.isStatic = true;
            pilarSalto.layer = 6;
            if (matMetal != null) pilarSalto.GetComponent<Renderer>().sharedMaterial = matMetal;
        }

        // F. Iluminación atmosférica en la fosa
        if (celdasFosa.Count > 0 && parentDynamic != null)
        {
            Vector2Int cLuz = celdasFosa[celdasFosa.Count / 2];
            GameObject luzFosa = new GameObject("Luz_Fosa_Atmosferica");
            luzFosa.transform.position = new Vector3(cLuz.x * cellSize, -prof * 0.3f, cLuz.y * cellSize);
            luzFosa.transform.SetParent(parentDynamic);

            Light l = luzFosa.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(1f, 0.4f, 0.1f);
            l.range = cellSize * 5f;
            l.intensity = 2.5f;
        }
    }

    private static void ConstruirPlataformaYRampasFisicas(
        ProceduralLevelGenerator generator,
        InfoHabitacion3D info,
        ProceduralLevelGenerator.CellType[,] grid,
        Transform parentStatic,
        Transform parentDynamic)
    {
        float cellSize = generator.cellSize;
        RectInt r = info.areaPlataforma;
        float h = info.alturaPlataforma;

        GameObject platGroup = new GameObject("Plataforma_Elevada_3D");
        platGroup.transform.SetParent(parentStatic);
        platGroup.isStatic = true;

        Vector3 centroPlat = new Vector3(
            (r.x + r.width * 0.5f) * cellSize,
            h,
            (r.y + r.height * 0.5f) * cellSize
        );
        Vector3 tamPlat = new Vector3(r.width * cellSize, 0.25f, r.height * cellSize);

        GameObject pisoPlataforma = GameObject.CreatePrimitive(PrimitiveType.Cube);
        pisoPlataforma.name = "Losa_Plataforma";
        pisoPlataforma.transform.position = centroPlat;
        pisoPlataforma.transform.localScale = tamPlat;
        pisoPlataforma.transform.SetParent(platGroup.transform);
        pisoPlataforma.isStatic = true;
        pisoPlataforma.layer = 6;
        if (matMetal != null) pisoPlataforma.GetComponent<Renderer>().sharedMaterial = matMetal;

        Vector3[] esquinas = {
            new Vector3(r.x * cellSize + 0.35f, h * 0.5f, r.y * cellSize + 0.35f),
            new Vector3((r.x + r.width) * cellSize - 0.35f, h * 0.5f, r.y * cellSize + 0.35f),
            new Vector3(r.x * cellSize + 0.35f, h * 0.5f, (r.y + r.height) * cellSize - 0.35f),
            new Vector3((r.x + r.width) * cellSize - 0.35f, h * 0.5f, (r.y + r.height) * cellSize - 0.35f)
        };

        foreach (var esq in esquinas)
        {
            GameObject col = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            col.name = "Columna_Soporte";
            col.transform.position = esq;
            col.transform.localScale = new Vector3(0.4f, h * 0.5f, 0.4f);
            col.transform.SetParent(platGroup.transform);
            col.isStatic = true;
            col.layer = 6;
            if (matMetal != null) col.GetComponent<Renderer>().sharedMaterial = matMetal;
        }

        Vector3 finRampa = new Vector3(
            (r.x + r.width * 0.5f) * cellSize,
            h,
            (r.y + r.height) * cellSize
        );
        Vector3 inicioRampa = finRampa + Vector3.forward * (cellSize * 1.6f) + Vector3.down * h + Vector3.up * 0.05f;

        CrearRampa(platGroup.transform, inicioRampa, finRampa, 1.8f, matRampa);

        Vector3 railIzq = new Vector3(r.x * cellSize, h + 0.45f, (r.y + r.height * 0.5f) * cellSize);
        CrearBarandilla(platGroup.transform, railIzq, true, r.height * cellSize);

        Vector3 railDer = new Vector3((r.x + r.width) * cellSize, h + 0.45f, (r.y + r.height * 0.5f) * cellSize);
        CrearBarandilla(platGroup.transform, railDer, true, r.height * cellSize);

        Vector3 railAtras = new Vector3((r.x + r.width * 0.5f) * cellSize, h + 0.45f, r.y * cellSize);
        CrearBarandilla(platGroup.transform, railAtras, false, r.width * cellSize);
    }

    public static void CrearRampa(Transform parent, Vector3 inicio, Vector3 fin, float ancho, Material material, bool conBordillos = true)
    {
        Vector3 delta = fin - inicio;
        float longitudPlana = new Vector2(delta.x, delta.z).magnitude;
        if (longitudPlana < 0.1f) return;

        float longitudPendiente = delta.magnitude;
        Vector3 centro = (inicio + fin) * 0.5f;

        GameObject rampa = GameObject.CreatePrimitive(PrimitiveType.Cube);
        rampa.name = "Rampa_Inclinada";
        rampa.transform.position = centro;
        rampa.transform.localScale = new Vector3(ancho, 0.15f, longitudPendiente);

        Quaternion rotacionHorizontal = Quaternion.LookRotation(new Vector3(delta.x, 0, delta.z));
        float anguloInclinacion = Mathf.Atan2(delta.y, longitudPlana) * Mathf.Rad2Deg;
        rampa.transform.rotation = rotacionHorizontal * Quaternion.Euler(-anguloInclinacion, 0, 0);

        rampa.transform.SetParent(parent);
        rampa.isStatic = true;
        rampa.layer = 6;
        if (material != null) rampa.GetComponent<Renderer>().sharedMaterial = material;

        if (conBordillos)
        {
            CrearBordilloRampa(rampa.transform, ancho * 0.5f, longitudPendiente);
            CrearBordilloRampa(rampa.transform, -ancho * 0.5f, longitudPendiente);
        }
    }

    private static void CrearBordilloRampa(Transform rampa, float offsetX, float longitud)
    {
        GameObject bordillo = GameObject.CreatePrimitive(PrimitiveType.Cube);
        bordillo.name = "Bordillo_Guia";
        bordillo.transform.SetParent(rampa.parent, false);
        bordillo.transform.rotation = rampa.rotation;
        bordillo.transform.position = rampa.position + rampa.right * offsetX + rampa.up * 0.2f;
        bordillo.transform.localScale = new Vector3(0.12f, 0.35f, longitud);
        bordillo.isStatic = true;
        bordillo.layer = 6;
        if (matMetal != null) bordillo.GetComponent<Renderer>().sharedMaterial = matMetal;
    }

    private static void CrearBarandilla(Transform parent, Vector3 pos, bool alineadoZ, float longitud)
    {
        GameObject railGroup = new GameObject("Barandilla");
        railGroup.transform.position = pos;
        railGroup.transform.SetParent(parent);
        railGroup.isStatic = true;

        GameObject pasamanos = GameObject.CreatePrimitive(PrimitiveType.Cube);
        pasamanos.name = "Pasamanos";
        pasamanos.transform.position = pos + Vector3.up * 0.45f;
        pasamanos.transform.localScale = alineadoZ
            ? new Vector3(0.08f, 0.08f, longitud)
            : new Vector3(longitud, 0.08f, 0.08f);
        pasamanos.transform.SetParent(railGroup.transform);
        pasamanos.isStatic = true;
        pasamanos.layer = 6;
        if (matMetal != null) pasamanos.GetComponent<Renderer>().sharedMaterial = matMetal;

        int postes = Mathf.Max(2, Mathf.RoundToInt(longitud / 2.0f) + 1);
        float paso = longitud / (postes - 1);
        float inicioOffset = -longitud * 0.5f;

        for (int i = 0; i < postes; i++)
        {
            float offset = inicioOffset + (i * paso);
            Vector3 posPoste = pos + (alineadoZ ? new Vector3(0, 0, offset) : new Vector3(offset, 0, 0));

            GameObject poste = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            poste.name = $"Poste_{i}";
            poste.transform.position = posPoste + Vector3.up * 0.22f;
            poste.transform.localScale = new Vector3(0.08f, 0.45f, 0.08f);
            poste.transform.SetParent(railGroup.transform);
            poste.isStatic = true;
            poste.layer = 6;
            if (matMetal != null) poste.GetComponent<Renderer>().sharedMaterial = matMetal;
        }
    }
}
