using UnityEditor;
using UnityEngine;

/// Point d'entrée en ligne de commande : -executeMethod Setup.Ping (vérifie que le projet s'ouvre).
public static class Setup
{
    public static void Ping() { Debug.Log("CANTINE projet ouvert : " + Application.unityVersion); }
}
