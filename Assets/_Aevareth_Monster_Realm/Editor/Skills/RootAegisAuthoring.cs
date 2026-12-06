using Aevareth.Adventure;
using UnityEditor;

namespace Aevareth.Editor
{
    public static class RootAegisAuthoring
    {
        public const string Id = "grass-root-aegis";
        public const string Prefab = "Assets/_Aevareth_Monster_Realm/Prefabs/Skills/" + Id + ".prefab";

        [MenuItem("Tools/Aevareth/Skills/Author Root Aegis Cinematic")]
        public static void Author() => WaterShieldOrbitAuthoring.AuthorElement(MapElement.Grass);
    }
}
