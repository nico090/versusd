using UnityEngine;
using VersusD.Gameplay.Configuration;

namespace VersusD.Gameplay.VisualEffects
{
    /// <summary>
    /// Saca la fantasia de los modelos: esconde alas, cascos, sombreros, hombreras, carcaj y
    /// armas, y en lugar de cada arma pone lo que se usa en una pelea de barras, colgado de la
    /// misma mano: piedra (arco), molotov (baston), cuchillo (dagas), bombo y palo (escudo y
    /// espada), y la tarjeta amarilla o roja del referi (armas de los enemigos).
    /// </summary>
    /// <remarks>
    /// <para>Solo visual y del lado del cliente: el arma sigue existiendo en el prefab y el
    /// servidor no se entera. Se esconde apagando el renderer, no el objeto, para no romper un
    /// hueso o un punto de disparo que cuelgue de el.</para>
    ///
    /// <para>Cada objeto nuevo se arma en el espacio de la malla que reemplaza, a lo largo de su
    /// eje mas largo: asi hereda la posicion, el agarre y la animacion que ya tenia el arma, sin
    /// un numero ajustado a mano por personaje. Todo cuelga de un objeto llamado "Equipo",
    /// el mismo que usa ClientBarraTint, para que el tinte no lo pinte encima.</para>
    /// </remarks>
    static class ClientFootballProps
    {
        public const string ContainerName = "Equipo";

        enum Prop
        {
            None,
            Hide,
            Piedra,
            Molotov,
            Cuchillo,
            Bombo,
            Palo,
            Tarjeta,
            Tonfa,
        }

        /// <summary>
        /// Esconde lo fantastico de <paramref name="character"/> y pone los objetos de cancha.
        /// <paramref name="barra"/> pinta banderin y bombo; null es un referi.
        /// </summary>
        public static void Dress(GameObject character, Barra? barra, bool bossReferee)
        {
            foreach (var renderer in character.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer is ParticleSystemRenderer) continue;
                if (IsOurs(renderer.transform)) continue;

                var prop = Classify(renderer.transform, barra == null);
                if (prop == Prop.None) continue;

                renderer.enabled = false;
                if (prop == Prop.Hide) continue;

                if (renderer is MeshRenderer && renderer.TryGetComponent(out MeshFilter filter) && filter.sharedMesh != null)
                {
                    Build(prop, renderer.transform, filter.sharedMesh.bounds, barra, bossReferee);
                }
            }
        }

        static bool IsOurs(Transform t)
        {
            for (; t != null; t = t.parent)
            {
                if (t.name == ContainerName || t.name == "Bufanda" || t.name == ClientCharacterLook.HairName) return true;
            }

            return false;
        }

        /// <summary>
        /// Que es esta pieza, por su nombre o el de sus dos padres: el trim de neon de un arma
        /// cuelga del arma, y las hombreras cuelgan de un "Gear_…".
        /// </summary>
        static Prop Classify(Transform t, bool referee)
        {
            var self = t.name;
            for (int depth = 0; depth < 3 && t != null; depth++, t = t.parent)
            {
                string n = t.name;
                if (n.StartsWith("Bone_")) continue;

                bool owner = depth == 0;
                if (n.Contains("Wings") || n.Contains("Hat") || n.Contains("Helmet") ||
                    n.Contains("ShoulderPad") || n.Contains("Quiver"))
                {
                    return Prop.Hide;
                }

                if (n.Contains("Weapon") || n.Contains("weapon") || n.Contains("Shield"))
                {
                    // El trim y otros hijos del arma se esconden; el reemplazo va una sola vez,
                    // en la malla del arma misma.
                    if (!owner) return Prop.Hide;
                    if (referee) return Prop.Tonfa;
                    if (n.Contains("Shield")) return Prop.Bombo;
                    // A distancia se tira lo que se tira en la cancha; cuerpo a cuerpo, palo o faca.
                    if (n.StartsWith("Archer")) return Prop.Piedra;
                    if (n.StartsWith("Mage")) return Prop.Molotov;
                    if (n.StartsWith("Rogue")) return Prop.Cuchillo;
                    if (n.StartsWith("Tank")) return Prop.Palo;
                    return Prop.Tarjeta;
                }
            }

            return Prop.None;
        }

        static void Build(Prop prop, Transform weapon, Bounds bounds, Barra? barra, bool bossReferee)
        {
            var body = weapon.root.GetComponentInChildren<SkinnedMeshRenderer>();
            s_Body = body != null ? body.sharedMaterial : null;

            var root = new GameObject(ContainerName).transform;
            root.SetParent(weapon, false);
            root.localPosition = bounds.center;

            // El eje largo de la malla, en su propio espacio.
            var size = bounds.size;
            Vector3 axis = size.x >= size.y && size.x >= size.z ? Vector3.right
                : size.y >= size.z ? Vector3.up : Vector3.forward;
            float length = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
            root.localRotation = Quaternion.FromToRotation(Vector3.up, axis);

            // Un metro del mundo en unidades de este espacio, para que los grosores sean reales.
            float lossy = Mathf.Max(0.0001f, Mathf.Abs(weapon.lossyScale.x));
            float m = 1f / lossy;

            var primary = barra?.Primary ?? Color.white;
            var secondary = barra?.Secondary ?? Color.black;

            switch (prop)
            {
                case Prop.Piedra:
                {
                    // Un cascote: dos bultos chatos y torcidos, no una bola.
                    root.localRotation = Quaternion.identity;
                    ClientFootballProjectiles.BuildRock(root, 0.2f * m);
                    break;
                }
                case Prop.Molotov:
                {
                    // Agarrada del cuello, con el trapo prendido arriba.
                    ClientFootballProjectiles.BuildMolotov(root, 0.32f * m, lit: true);
                    break;
                }
                case Prop.Cuchillo:
                {
                    float blade = Mathf.Clamp(length * 0.6f, 0.16f * m, 0.3f * m);
                    var handle = Piece(PrimitiveType.Cube, root, Mat(new Color(0.12f, 0.09f, 0.07f)));
                    handle.localPosition = new Vector3(0f, -blade * 0.45f, 0f);
                    handle.localScale = new Vector3(0.035f * m, 0.11f * m, 0.025f * m);
                    var steel = Piece(PrimitiveType.Cube, root, Mat(new Color(0.78f, 0.80f, 0.84f)));
                    steel.localPosition = new Vector3(0f, -blade * 0.45f + 0.055f * m + blade * 0.5f, 0f);
                    steel.localScale = new Vector3(0.04f * m, blade, 0.008f * m);
                    var tip = Piece(PrimitiveType.Cube, root, Mat(new Color(0.78f, 0.80f, 0.84f)));
                    tip.localPosition = steel.localPosition + new Vector3(0.007f * m, blade * 0.5f, 0f);
                    tip.localRotation = Quaternion.Euler(0f, 0f, 45f);
                    tip.localScale = new Vector3(0.028f * m, 0.028f * m, 0.008f * m);
                    break;
                }
                case Prop.Bombo:
                {
                    // El escudo es chato: el bombo mira hacia afuera como el escudo, por su eje corto.
                    Vector3 thin = size.x <= size.y && size.x <= size.z ? Vector3.right
                        : size.y <= size.z ? Vector3.up : Vector3.forward;
                    root.localRotation = Quaternion.FromToRotation(Vector3.up, thin);
                    float diameter = Mathf.Clamp(length, 0.35f * m, 0.7f * m);
                    var drum = Piece(PrimitiveType.Cylinder, root, Mat(primary));
                    drum.localScale = new Vector3(diameter, 0.16f * m, diameter);
                    foreach (float side in new[] { -1f, 1f })
                    {
                        var head = Piece(PrimitiveType.Cylinder, root, Mat(new Color(0.96f, 0.95f, 0.90f)));
                        head.localPosition = new Vector3(0f, side * 0.17f * m, 0f);
                        head.localScale = new Vector3(diameter * 0.96f, 0.01f * m, diameter * 0.96f);
                    }

                    var band = Piece(PrimitiveType.Cylinder, root, Mat(secondary));
                    band.localScale = new Vector3(diameter * 1.02f, 0.05f * m, diameter * 1.02f);
                    break;
                }
                case Prop.Palo:
                {
                    // Un garrote de madera, mas grueso en la punta, con cinta en el mango.
                    float reach = Mathf.Clamp(length, 0.6f * m, 1.1f * m);
                    var wood = Mat(new Color(0.50f, 0.33f, 0.18f));
                    var shaft = Piece(PrimitiveType.Cylinder, root, wood);
                    shaft.localScale = new Vector3(0.05f * m, reach * 0.5f, 0.05f * m);
                    var head = Piece(PrimitiveType.Cylinder, root, wood);
                    head.localPosition = new Vector3(0f, reach * 0.3f, 0f);
                    head.localScale = new Vector3(0.085f * m, reach * 0.2f, 0.085f * m);
                    var tape = Piece(PrimitiveType.Cylinder, root, Mat(primary));
                    tape.localPosition = new Vector3(0f, -reach * 0.38f, 0f);
                    tape.localScale = new Vector3(0.058f * m, 0.06f * m, 0.058f * m);
                    break;
                }
                case Prop.Tonfa:
                {
                    // La tonfa de la policia: un baston negro con el mango de costado.
                    float reach = Mathf.Clamp(length, 0.5f * m, 0.75f * m);
                    var black = Mat(new Color(0.06f, 0.06f, 0.07f));
                    var shaft = Piece(PrimitiveType.Cylinder, root, black);
                    shaft.localScale = new Vector3(0.045f * m, reach * 0.5f, 0.045f * m);
                    var grip = Piece(PrimitiveType.Cylinder, root, black);
                    grip.localPosition = new Vector3(0.06f * m, -reach * 0.25f, 0f);
                    grip.localRotation = Quaternion.Euler(0f, 0f, 90f);
                    grip.localScale = new Vector3(0.04f * m, 0.06f * m, 0.04f * m);
                    break;
                }
                case Prop.Tarjeta:
                {
                    root.localRotation = Quaternion.identity;
                    var card = Piece(PrimitiveType.Cube, root,
                        Mat(bossReferee ? new Color(0.90f, 0.10f, 0.10f) : new Color(1f, 0.85f, 0.10f)));
                    card.localPosition = new Vector3(0f, 0.08f * m, 0f);
                    card.localScale = new Vector3(0.14f * m, 0.20f * m, 0.012f * m);
                    break;
                }
            }
        }

        /// <summary>El cuerpo del personaje que se esta equipando: el molde toon de sus cosas.</summary>
        static Material s_Body;

        /// <summary>Con la luz toon del cuerpo y opaco: con el material plano se veia de plastico.</summary>
        static Material Mat(Color colour) => ClientToonPaint.Paint(colour, s_Body, "Equipo");

        static Transform Piece(PrimitiveType type, Transform parent, Material material)
        {
            var go = GameObject.CreatePrimitive(type);
            var collider = go.GetComponent<Collider>();
            if (collider != null) Object.Destroy(collider);
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (material != null) renderer.sharedMaterial = material;
            go.transform.SetParent(parent, false);
            return go.transform;
        }
    }
}
