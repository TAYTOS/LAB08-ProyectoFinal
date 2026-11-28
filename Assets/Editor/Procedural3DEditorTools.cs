#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

public static class Procedural3DEditorTools
{
    private static Vector3 ObtenerPuntoFrenteJugador(float distancia = 6f)
    {
        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player != null)
        {
            return player.transform.position + player.transform.forward * distancia;
        }
        if (SceneView.lastActiveSceneView != null)
        {
            return SceneView.lastActiveSceneView.pivot;
        }
        return Vector3.zero;
    }

    [MenuItem("Tools/Arquitectura 3D/1. Instanciar Plataforma y Rampa de Prueba", false, 1)]
    public static void SpawnTestPlataformaYRampa()
    {
        Vector3 basePos = ObtenerPuntoFrenteJugador(7f);
        basePos.y = 0f;

        GameObject root = new GameObject("Test_Plataforma_Y_Rampa_3D");
        root.transform.position = basePos;

        Material matMetal = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Arquitectura3D_Metal.mat");
        Material matRampa = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Arquitectura3D_Rampa.mat");

        float altura = 2.8f;
        Vector3 platCenter = basePos + Vector3.forward * 5f + Vector3.up * altura;
        Vector3 platSize = new Vector3(6f, 0.25f, 6f);

        // Plataforma superior
        GameObject plat = GameObject.CreatePrimitive(PrimitiveType.Cube);
        plat.name = "Plataforma_Superior";
        plat.transform.position = platCenter;
        plat.transform.localScale = platSize;
        plat.transform.SetParent(root.transform);
        if (matMetal != null) plat.GetComponent<Renderer>().sharedMaterial = matMetal;

        // Columnas
        Vector3[] corners = {
            platCenter + new Vector3(-2.6f, -altura * 0.5f, -2.6f),
            platCenter + new Vector3(2.6f, -altura * 0.5f, -2.6f),
            platCenter + new Vector3(-2.6f, -altura * 0.5f, 2.6f),
            platCenter + new Vector3(2.6f, -altura * 0.5f, 2.6f)
        };
        foreach (var c in corners)
        {
            GameObject col = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            col.name = "Columna_Soporte";
            col.transform.position = c;
            col.transform.localScale = new Vector3(0.5f, altura * 0.5f, 0.5f);
            col.transform.SetParent(root.transform);
            if (matMetal != null) col.GetComponent<Renderer>().sharedMaterial = matMetal;
        }

        // Rampa de acceso
        Vector3 rampaInicio = basePos + Vector3.forward * 0.5f + Vector3.up * 0.05f;
        Vector3 rampaFin = platCenter - Vector3.forward * (platSize.z * 0.5f);
        Procedural3DArchitecture.CrearRampa(root.transform, rampaInicio, rampaFin, 2.2f, matRampa);

        Undo.RegisterCreatedObjectUndo(root, "Instanciar Plataforma y Rampa de Prueba");
        Selection.activeGameObject = root;

        Debug.Log("<b>[Arquitectura 3D]</b> ¡Plataforma y rampa de prueba instanciadas! Puedes subir corriendo por la rampa o saltar (ESPACIO).");
    }

    [MenuItem("Tools/Arquitectura 3D/2. Instanciar Desfiladero y Puente de Prueba", false, 2)]
    public static void SpawnTestDesfiladeroYPuente()
    {
        Vector3 basePos = ObtenerPuntoFrenteJugador(8f);
        basePos.y = 0f;

        GameObject root = new GameObject("Test_Desfiladero_Y_Puente_3D");
        root.transform.position = basePos;

        Material matMetal = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Arquitectura3D_Metal.mat");
        Material matPuente = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Arquitectura3D_Puente.mat");
        Material matDesfiladero = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Arquitectura3D_Desfiladero.mat");

        float prof = 4.0f;
        float anchoFosa = 6f;
        float largoFosa = 12f;

        // Suelo del abismo
        GameObject sueloFosa = GameObject.CreatePrimitive(PrimitiveType.Cube);
        sueloFosa.name = "Suelo_Abismo";
        sueloFosa.transform.position = basePos + Vector3.down * (prof + 0.5f);
        sueloFosa.transform.localScale = new Vector3(anchoFosa, 1f, largoFosa);
        sueloFosa.transform.SetParent(root.transform);
        if (matDesfiladero != null) sueloFosa.GetComponent<Renderer>().sharedMaterial = matDesfiladero;

        // Paredes del desfiladero (Barrancos)
        GameObject paredIzq = GameObject.CreatePrimitive(PrimitiveType.Cube);
        paredIzq.name = "Barranco_Izquierdo";
        paredIzq.transform.position = basePos + Vector3.left * (anchoFosa * 0.5f + 0.1f) + Vector3.down * (prof * 0.5f);
        paredIzq.transform.localScale = new Vector3(0.2f, prof, largoFosa);
        paredIzq.transform.SetParent(root.transform);
        if (matDesfiladero != null) paredIzq.GetComponent<Renderer>().sharedMaterial = matDesfiladero;

        GameObject paredDer = GameObject.CreatePrimitive(PrimitiveType.Cube);
        paredDer.name = "Barranco_Derecho";
        paredDer.transform.position = basePos + Vector3.right * (anchoFosa * 0.5f + 0.1f) + Vector3.down * (prof * 0.5f);
        paredDer.transform.localScale = new Vector3(0.2f, prof, largoFosa);
        paredDer.transform.SetParent(root.transform);
        if (matDesfiladero != null) paredDer.GetComponent<Renderer>().sharedMaterial = matDesfiladero;

        // Puente suspendido cruzando la fosa
        GameObject puente = GameObject.CreatePrimitive(PrimitiveType.Cube);
        puente.name = "Puente_Suspendido";
        puente.transform.position = basePos + Vector3.down * 0.12f;
        puente.transform.localScale = new Vector3(anchoFosa + 1f, 0.24f, 2.5f);
        puente.transform.SetParent(root.transform);
        if (matPuente != null) puente.GetComponent<Renderer>().sharedMaterial = matPuente;

        // Pilares del puente
        GameObject pilarPuente = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        pilarPuente.name = "Pilar_Puente";
        pilarPuente.transform.position = basePos + Vector3.down * (prof * 0.5f);
        pilarPuente.transform.localScale = new Vector3(0.4f, prof * 0.5f, 0.4f);
        pilarPuente.transform.SetParent(root.transform);
        if (matMetal != null) pilarPuente.GetComponent<Renderer>().sharedMaterial = matMetal;

        Undo.RegisterCreatedObjectUndo(root, "Instanciar Desfiladero y Puente de Prueba");
        Selection.activeGameObject = root;

        Debug.Log("<b>[Arquitectura 3D]</b> ¡Desfiladero abismal y puente instanciados! Cruza el puente con cuidado o salta sobre el abismo.");
    }

    [MenuItem("Tools/Arquitectura 3D/3. Instanciar Pit Room (Celosía de Salto) de Prueba", false, 3)]
    public static void SpawnTestPitRoom()
    {
        Vector3 basePos = ObtenerPuntoFrenteJugador(10f);
        basePos.y = 0f;

        GameObject root = new GameObject("Test_PitRoom_Celosia_3D");
        root.transform.position = basePos;

        Material matDesfiladero = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Arquitectura3D_Desfiladero.mat");
        Material matPuente = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Arquitectura3D_Puente.mat");
        Material matMetal = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Arquitectura3D_Metal.mat");
        Material matRampa = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Arquitectura3D_Rampa.mat");

        float prof = 4.0f;
        int size = 12; // 12x12 metros
        float cellSize = 2f;

        // Suelo del fondo del abismo
        GameObject fondo = GameObject.CreatePrimitive(PrimitiveType.Cube);
        fondo.name = "Suelo_Fondo_Pit";
        fondo.transform.position = basePos + Vector3.down * (prof + 0.5f);
        fondo.transform.localScale = new Vector3(size, 1f, size);
        fondo.transform.SetParent(root.transform);
        if (matDesfiladero != null) fondo.GetComponent<Renderer>().sharedMaterial = matDesfiladero;

        // Pasarelas cruzadas (caminos de 2m de ancho formando cuadrícula con huecos para saltar)
        for (int x = -size / 2; x <= size / 2; x += (int)cellSize)
        {
            for (int z = -size / 2; z <= size / 2; z += (int)cellSize)
            {
                bool esPasarela = (Mathf.Abs(x) % 4 == 0 || Mathf.Abs(z) % 4 == 0 || Mathf.Abs(x) >= (size / 2 - 1) || Mathf.Abs(z) >= (size / 2 - 1));
                if (esPasarela)
                {
                    GameObject pasarela = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    pasarela.name = $"Viga_{x}_{z}";
                    pasarela.transform.position = basePos + new Vector3(x, -0.12f, z);
                    pasarela.transform.localScale = new Vector3(cellSize, 0.24f, cellSize);
                    pasarela.transform.SetParent(root.transform);
                    if (matPuente != null) pasarela.GetComponent<Renderer>().sharedMaterial = matPuente;

                    if (Mathf.Abs(x) % 4 == 0 && Mathf.Abs(z) % 4 == 0)
                    {
                        GameObject pilar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                        pilar.name = $"Pilar_{x}_{z}";
                        pilar.transform.position = basePos + new Vector3(x, -prof * 0.5f, z);
                        pilar.transform.localScale = new Vector3(0.5f, prof, 0.5f);
                        pilar.transform.SetParent(root.transform);
                        if (matMetal != null) pilar.GetComponent<Renderer>().sharedMaterial = matMetal;
                    }
                }
            }
        }

        // Rampa de salida del fondo
        Vector3 rampaInicio = basePos + new Vector3(-size * 0.35f, -prof + 0.05f, -size * 0.35f);
        Vector3 rampaFin = rampaInicio + Vector3.forward * 4.5f + Vector3.up * prof;
        Procedural3DArchitecture.CrearRampa(root.transform, rampaInicio, rampaFin, 1.8f, matRampa);

        Undo.RegisterCreatedObjectUndo(root, "Instanciar Pit Room de Prueba");
        Selection.activeGameObject = root;

        Debug.Log("<b>[Arquitectura 3D]</b> ¡Pit Room de prueba instanciada (Imagen 4)! Salta entre las pasarelas o desciende a la fosa inferior.");
    }

    [MenuItem("Tools/Arquitectura 3D/4. Instanciar Gran Atrio Vertical de Prueba", false, 4)]
    public static void SpawnTestAtrioVertical()
    {
        Vector3 basePos = ObtenerPuntoFrenteJugador(12f);
        basePos.y = 0f;

        GameObject root = new GameObject("Test_Atrio_Vertical_3D");
        root.transform.position = basePos;

        Material matMetal = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Arquitectura3D_Metal.mat");
        float altura = 16f;
        float ancho = 16f;

        // Suelo patio
        GameObject patio = GameObject.CreatePrimitive(PrimitiveType.Cube);
        patio.name = "Patio_Atrio";
        patio.transform.position = basePos + Vector3.down * 0.5f;
        patio.transform.localScale = new Vector3(ancho, 1f, ancho);
        patio.transform.SetParent(root.transform);

        // Columnas y ventanas en las 4 esquinas/fachadas
        float[] alturasPiso = { 3.5f, 7f, 10.5f, 14f };
        foreach (float y in alturasPiso)
        {
            for (float x = -ancho * 0.4f; x <= ancho * 0.4f; x += 3.5f)
            {
                GameObject winN = GameObject.CreatePrimitive(PrimitiveType.Cube);
                winN.name = "Ventana_Fachada";
                winN.transform.position = basePos + new Vector3(x, y, ancho * 0.48f);
                winN.transform.localScale = new Vector3(1.4f, 1.6f, 0.25f);
                winN.transform.SetParent(root.transform);
                if (matMetal != null) winN.GetComponent<Renderer>().sharedMaterial = matMetal;

                GameObject winS = GameObject.CreatePrimitive(PrimitiveType.Cube);
                winS.name = "Ventana_Fachada";
                winS.transform.position = basePos + new Vector3(x, y, -ancho * 0.48f);
                winS.transform.localScale = new Vector3(1.4f, 1.6f, 0.25f);
                winS.transform.SetParent(root.transform);
                if (matMetal != null) winS.GetComponent<Renderer>().sharedMaterial = matMetal;
            }
        }

        Undo.RegisterCreatedObjectUndo(root, "Instanciar Gran Atrio Vertical de Prueba");
        Selection.activeGameObject = root;

        Debug.Log("<b>[Arquitectura 3D]</b> ¡Gran Atrio Vertical instanciado (Imagen 5)! Espacio monumental de 16m de altura con ventanas de fachada interior.");
    }

    [MenuItem("Tools/Arquitectura 3D/5. Instanciar Mostrador y Mezzanine de Prueba", false, 5)]
    public static void SpawnTestMezzanineCounter()
    {
        Vector3 basePos = ObtenerPuntoFrenteJugador(6f);
        basePos.y = 0f;

        GameObject root = new GameObject("Test_Mezzanine_Counter_3D");
        root.transform.position = basePos;

        Material matMetal = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Arquitectura3D_Metal.mat");
        Material matPuente = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Arquitectura3D_Puente.mat");
        Material matRampa = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Arquitectura3D_Rampa.mat");

        // Murete / mostrador bajo saltable (altura 1.1m)
        GameObject murete = GameObject.CreatePrimitive(PrimitiveType.Cube);
        murete.name = "Murete_Mostrador_Saltable";
        murete.transform.position = basePos + Vector3.forward * 3f + Vector3.up * 0.55f;
        murete.transform.localScale = new Vector3(5.5f, 1.1f, 0.35f);
        murete.transform.SetParent(root.transform);
        if (matMetal != null) murete.GetComponent<Renderer>().sharedMaterial = matMetal;

        GameObject tope = GameObject.CreatePrimitive(PrimitiveType.Cube);
        tope.name = "Tope_Mostrador";
        tope.transform.position = basePos + Vector3.forward * 3f + Vector3.up * 1.12f;
        tope.transform.localScale = new Vector3(5.6f, 0.08f, 0.5f);
        tope.transform.SetParent(root.transform);
        if (matPuente != null) tope.GetComponent<Renderer>().sharedMaterial = matPuente;

        // Plataforma detrás del mostrador (altura 1.3m) con rampa
        Vector3 platPos = basePos + Vector3.forward * 6f + Vector3.up * 1.3f;
        GameObject plat = GameObject.CreatePrimitive(PrimitiveType.Cube);
        plat.name = "Plataforma_Mezzanine";
        plat.transform.position = platPos;
        plat.transform.localScale = new Vector3(5f, 0.2f, 4f);
        plat.transform.SetParent(root.transform);
        if (matMetal != null) plat.GetComponent<Renderer>().sharedMaterial = matMetal;

        Vector3 rampaIni = basePos + Vector3.forward * 4f;
        Vector3 rampaFin = platPos - Vector3.forward * 2f;
        Procedural3DArchitecture.CrearRampa(root.transform, rampaIni, rampaFin, 1.6f, matRampa);

        Undo.RegisterCreatedObjectUndo(root, "Instanciar Mostrador y Mezzanine de Prueba");
        Selection.activeGameObject = root;

        Debug.Log("<b>[Arquitectura 3D]</b> ¡Mostrador saltable y mezzanine instanciados (Imagen 3)! Salta sobre el mostrador con ESPACIO.");
    }

    [MenuItem("Tools/Arquitectura 3D/3. Regenerar Nivel con Semilla Actual", false, 10)]
    public static void RegenerarNivel()
    {
        if (Application.isPlaying && ProceduralLevelGenerator.Instance != null)
        {
            ProceduralLevelGenerator.Instance.RegenerarConSemillaActual();
            Debug.Log($"<b>[Arquitectura 3D]</b> ¡Nivel regenerado determinísticamente con la semilla: '{ProceduralLevelGenerator.Instance.levelSeed}'!");
        }
        else
        {
            Debug.Log("<b>[Arquitectura 3D]</b> Entra en modo PLAY y se generará automáticamente el mapa 3D completo.");
        }
    }

    [MenuItem("Tools/Arquitectura 3D/4. Regenerar Nivel con Nueva Semilla Aleatoria", false, 11)]
    public static void RegenerarNivelNuevaSemilla()
    {
        if (Application.isPlaying && ProceduralLevelGenerator.Instance != null)
        {
            ProceduralLevelGenerator.Instance.RegenerarConNuevaSemilla();
            Debug.Log($"<b>[Arquitectura 3D]</b> ¡Nivel regenerado con nueva semilla aleatoria: '{ProceduralLevelGenerator.Instance.levelSeed}'!");
        }
        else
        {
            Debug.Log("<b>[Arquitectura 3D]</b> Entra en modo PLAY y se generará automáticamente el mapa 3D completo.");
        }
    }
}
#endif
