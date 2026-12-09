using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;

namespace DaleMod;

// Objets du jeu créés ou gardés par le mod (listes, emotes, sons, modèles mis en cache) : le ramasse-miettes du jeu
// (IL2CPP) ne voit pas nos références et peut les libérer ; l'objet devient alors inutilisable
// (ObjectCollectedException, plantage du jeu vu dans la roue des emotes). Un handle fort les garde en vie pour de bon.
static class KeepAlive
{
    internal static T Pin<T>(T o) where T : Il2CppObjectBase
    {
        if (o != null && o.Pointer != System.IntPtr.Zero) IL2CPP.il2cpp_gchandle_new(o.Pointer, false);
        return o;
    }
}
