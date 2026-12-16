// Ответственность: воспроизводимая сборка художественной версии детской комнаты.
// SPEC: §5, §12, §13. Художественная подготовка начата досрочно по запросу пользователя.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Nook;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Nook.Editor
{
    /// <summary>Собирает единственную игровую локацию из установленных наборов мебели.</summary>
    public static partial class NookRoomBuilder
    {
        /// <summary>Художественная сцена комнаты; техническая сцена M1 сохранена отдельно.</summary>
        public const string ScenePath = "Assets/Scenes/NookRoom.unity";
        private const string Art = "Assets/Nook/Art/Room";
        private static readonly Dictionary<string, Material> Materials = new();
        private static Transform architecture, furniture, details;
        private static SurfaceProfile smooth, rough, porous;
        private static readonly Color Cream = Hex("F3E7CF"), Teal = Hex("668E91"), Coral = Hex("CF826A"), Gold = Hex("D8AD64");

        /// <summary>Собирает комнату и переносит в неё существующую машину с XR-камерой.</summary>
        [MenuItem("Nook/Room/Build Children's Room")]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Остановите Play Mode.");
            if (SceneManager.GetActiveScene().isDirty) throw new InvalidOperationException("Сохраните открытую сцену перед сборкой комнаты.");
            Directory.CreateDirectory(Art + "/Materials");
            Directory.CreateDirectory(Art + "/Meshes");
            AssetDatabase.Refresh(); Materials.Clear();
            smooth = AssetDatabase.LoadAssetAtPath<SurfaceProfile>("Assets/Nook/Surfaces/Smooth.asset");
            rough = AssetDatabase.LoadAssetAtPath<SurfaceProfile>("Assets/Nook/Surfaces/Rough.asset");
            porous = AssetDatabase.LoadAssetAtPath<SurfaceProfile>("Assets/Nook/Surfaces/Porous.asset");
            if (!smooth || !rough || !porous) throw new InvalidOperationException("Сначала подготовьте профили M1.");
            var scene = EditorSceneManager.OpenScene(NookDrivingSetup.DrivingScenePath, OpenSceneMode.Single);
            foreach (var root in scene.GetRootGameObjects())
                if (root.name != "Nook Car" && root.name != "XR Interaction Manager") Object.DestroyImmediate(root);
            architecture = new GameObject("01 Architecture — 8 x 9 m").transform;
            furniture = new GameObject("02 Furniture").transform;
            details = new GameObject("03 Toys and Details").transform;
            Shell(); Floor(); Window(); MajorFurniture(); Toys(); WallArt(); Lighting();
            var car = Object.FindFirstObjectByType<CarController>();
            car.transform.SetPositionAndRotation(new Vector3(-.25f,.10765f,-3.7f),Quaternion.identity);
            NookCarSceneSetup.Apply(car);
            var origin = car.GetComponentInChildren<XROrigin>();
            origin.Camera.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            origin.Camera.farClipPlane = 35f;
            origin.Camera.backgroundColor = Hex("ADB9BD");
            EditorSceneManager.SaveScene(scene,ScenePath);
            EditorBuildSettings.scenes = new[] {new EditorBuildSettingsScene(ScenePath,true)}
                .Concat(EditorBuildSettings.scenes.Where(s => s.path != ScenePath)).ToArray();
            AssetDatabase.SaveAssets();
            FrameRoom();
            Validate();
            Debug.Log("NOOK_ROOM_BUILT: " + ScenePath);
        }

        private static void Shell()
        {
            Box("Back Wall",new(0,1.7f,4.6f),new(8.4f,3.4f,.2f),"Sage Wall",Teal,rough,architecture);
            Box("Left Wall",new(-4.1f,1.7f,0),new(.2f,3.4f,9.2f),"Linen Wall",Hex("DFD6C0"),rough,architecture);
            Box("Front Wall",new(0,1.7f,-4.6f),new(8.4f,3.4f,.2f),"Linen Wall",Hex("DFD6C0"),rough,architecture);
            Box("Ceiling",new(0,3.5f,0),new(8.4f,.2f,9.4f),"Ceiling",Hex("F6ECD8"),rough,architecture);
            // Проём окна: z=.05..2.75, y=1.05..2.65.
            Box("Right Wall Front",new(4.1f,1.7f,-2.225f),new(.2f,3.4f,4.55f),"Linen Wall",Hex("DFD6C0"),rough,architecture);
            Box("Right Wall Back",new(4.1f,1.7f,3.625f),new(.2f,3.4f,1.75f),"Linen Wall",Hex("DFD6C0"),rough,architecture);
            Box("Right Wall Below Window",new(4.1f,.525f,1.4f),new(.2f,1.05f,2.7f),"Linen Wall",Hex("DFD6C0"),rough,architecture);
            Box("Right Wall Above Window",new(4.1f,3.025f,1.4f),new(.2f,.75f,2.7f),"Linen Wall",Hex("DFD6C0"),rough,architecture);
            foreach(float z in new[]{-4.47f,4.47f})
            {
                Box("Baseboard",new(0,.09f,z),new(8,.18f,.06f),"Ivory Trim",Cream,smooth,architecture);
                Box(z<0?"Front Picture Rail":"Back Picture Rail",new(0,2.96f,z),new(8,.045f,.04f),"Ivory Trim",Cream,null,architecture);
            }
            foreach(float x in new[]{-3.97f,3.97f})
                Box("Baseboard",new(x,.09f,0),new(.06f,.18f,9),"Ivory Trim",Cream,smooth,architecture);
            // Нижняя панель задней стены и тонкие вертикальные рейки.
            Box("Wainscot",new(0,.48f,4.465f),new(7.94f,.72f,.035f),"Wainscot",Hex("88A5A1"),rough,architecture);
            Box("Wainscot Cap",new(0,.88f,4.43f),new(7.94f,.07f,.08f),"Ivory Trim",Cream,smooth,architecture);
            for(int i=0;i<20;i++)
                Box("Wainscot Batten",new(-3.8f+i*.4f,.48f,4.43f),new(.025f,.7f,.025f),"Wainscot Edge",Hex("9AB3AA"),null,architecture);
            var door = Place("QuaterniusHouseInterior","Door_7","Closed Bedroom Door",new(-2.4f,0,-4.42f),2.15f,Vector3.up,180,furniture,true,rough);
            // Дверь декоративная; замкнутая стена за ней сохраняет одну локацию.
        }

        private static void Floor()
        {
            Box("Parquet Support",new(0,-.105f,0),new(8,.2f,9),"Floor Underlay",Hex("8C674B"),smooth,architecture);
            var planks = new GameObject("Parquet Planks — visual only").transform;planks.SetParent(architecture);
            var colors = new[]{"C89B6C","D5AD7E","CFA575","DDB98D","C09A70","D8AF7E"};
            for(int x=0;x<32;x++)
            {
                float start = -4.5f;
                int index=0;
                while(start<4.49f)
                {
                    float length=Mathf.Min(index==0 && x%2==1 ? .9f : 1.8f,4.5f-start);
                    int color=(x*13+index*7)%colors.Length;
                    Box("Oak Plank",new(-3.875f+x*.25f,-.0025f,start+length/2),new(.246f,.005f,length-.005f),"Oak "+color,Hex(colors[color]),null,planks);
                    start+=length;index++;
                }
            }
            // В редакторе объединяем визуальные плашки по шести материалам, не меняя единый коллайдер пола.
            var parts=planks.GetComponentsInChildren<MeshFilter>();
            foreach(var group in parts.GroupBy(p=>p.GetComponent<MeshRenderer>().sharedMaterial))
            {
                string path=Art+"/Meshes/Parquet_"+group.Key.name+".asset";
                var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if(!mesh){mesh=new Mesh();AssetDatabase.CreateAsset(mesh,path);}else mesh.Clear();
                mesh.CombineMeshes(group.Select(p=>new CombineInstance{mesh=p.sharedMesh,transform=p.transform.localToWorldMatrix}).ToArray());
                EditorUtility.SetDirty(mesh);
                var batch=new GameObject("Parquet Batch "+group.Key.name);batch.transform.SetParent(planks);
                batch.AddComponent<MeshFilter>().sharedMesh=mesh;batch.AddComponent<MeshRenderer>().sharedMaterial=group.Key;
            }
            foreach(var p in parts)Object.DestroyImmediate(p.gameObject);
            var rug=Place("KenneyFurniture","rugRounded","Soft Play Rug",new(0,.001f,-.35f),3.15f,Vector3.right,0,furniture,true,porous);
            Tint(rug,"carpetDarker",Mat("Rug Border",Hex("567F85")));
            Tint(rug,"carpet",Mat("Rug Field",Hex("8EB7B6")));
            // Небольшие игровые метки на ковре — плоские диски без коллизии.
            for(int i=0;i<5;i++)
                Disc("Rug Dot",new(-.9f+i*.45f,.023f,-.35f),.045f,Mat("Rug Stitch",Hex("CEE0CB")),details);
        }

        private static void Window()
        {
            var trim=Mat("Ivory Trim",Cream);
            Box("Window Sill",new(3.86f,1.045f,1.4f),new(.5f,.09f,2.9f),"Ivory Trim",Cream,smooth,architecture);
            foreach(float z in new[]{.05f,2.75f}) Box("Window Jamb",new(4.015f,1.86f,z),new(.16f,1.72f,.085f),"Ivory Trim",Cream,smooth,architecture);
            foreach(float y in new[]{1.08f,2.64f})Box("Window Header",new(4.015f,y,1.4f),new(.16f,.085f,2.78f),"Ivory Trim",Cream,smooth,architecture);
            Box("Window Mullion",new(3.97f,1.86f,1.4f),new(.08f,1.6f,.055f),"Ivory Trim",Cream,smooth,architecture);
            Box("Window Crossbar",new(3.97f,1.92f,1.4f),new(.08f,.05f,2.7f),"Ivory Trim",Cream,smooth,architecture);
            var sky=Box("Evening Sky",new(4.14f,1.86f,1.4f),new(.02f,1.56f,2.65f),"Dusk Sky",Hex("A6C2C4"),smooth,architecture);
            sky.GetComponent<Renderer>().sharedMaterial=Emissive("Dusk Sky",Hex("97BBBD"),.3f);
            var curtain=Place("QuaterniusHouseInterior","Curtains_Double","Blue Linen Curtains",new(3.53f,1.12f,1.4f),1.66f,Vector3.up,90,furniture,false,porous);
            var cloth=Mat("Curtain Linen",Hex("9CA9AE"));cloth.SetFloat("_Cull",0);
            Tint(curtain,"Couch_Blue",cloth);
            var oldBounds=BoundsOf(curtain);
            var curtainScale=curtain.transform.localScale;curtainScale.x*=2.15f;curtain.transform.localScale=curtainScale;
            var newBounds=BoundsOf(curtain);curtain.transform.position+=oldBounds.center-newBounds.center;
            // Ограничитель — стекло, отдельный от декоративной шторы.
            Box("Window Glass Collider",new(4.03f,1.87f,1.4f),new(.025f,1.55f,2.6f),"Dusk Sky",Hex("A6C2C4"),smooth,architecture).GetComponent<Renderer>().enabled=false;
        }

        private static void MajorFurniture()
        {
            var bed=Place("KenneyFurniture","bedSingle","Bed — Blanket Mountain",new(-2.85f,0,2.85f),2.2f,Vector3.forward,0,furniture,true,rough);
            Tint(bed,"wood",Mat("Furniture Maple",Hex("B89970")));
            Tint(bed,"carpetWhite",Mat("Warm Cotton",Cream));
            Tint(bed,"carpet",Mat("Bed Quilt",Hex("6E9695")));
            // Матрас/одеяло и подушка — пористые; деревянная рама остаётся Rough.
            foreach(var t in bed.GetComponentsInChildren<Transform>())
                if(t.name=="cover"||t.name=="pillow")t.gameObject.AddComponent<SurfaceSystem>().Configure(porous);
            var bedside=Place("QuaterniusHouseInterior","NightStand_1","Bedside Cabinet",new(-1.85f,0,3.65f),.52f,Vector3.up,180,furniture,true,rough);
            Place("KenneyFurniture","lampRoundTable","Bedside Lamp",new(-1.85f,.52f,3.65f),.4f,Vector3.up,0,details,false,null);
            Physics.SyncTransforms();
            var upper=new Vector3(-2.85f,BoundsOf(bed).max.y,1.91f);
            var ray=new Ray(upper+Vector3.up,Vector3.down);
            upper.y=bed.GetComponentsInChildren<Collider>()
                .Select(c=>c.Raycast(ray,out var hit,2f)?hit.point.y:0f).Max();
            var lower=new Vector3(-2.85f,0f,.50f);
            var rotation=Quaternion.LookRotation(upper-lower,Vector3.up);
            var quilt=Box("Blanket Slope",(upper+lower)*.5f-rotation*Vector3.up*.0175f,
                new(.84f,.035f,Vector3.Distance(upper,lower)),"Bed Quilt",Hex("6E9695"),porous,furniture);
            quilt.transform.rotation=rotation;
            var desk=Place("KenneyFurniture","desk","Writing Desk — Plateau",new(3.25f,0,1.48f),.79f,Vector3.up,90,furniture,true,smooth);
            Tint(desk,"wood",Mat("Desk Ivory",Cream));
            var chair=Place("KenneyFurniture","chairDesk","Desk Chair",new(2.22f,0,1.48f),.95f,Vector3.up,270,furniture,true,smooth);
            Tint(chair,"carpet",Mat("Chair Coral",Coral));
            Place("PolyKitChildRoom","Study_Light","Desk Lamp",new(3.38f,.79f,2.03f),.44f,Vector3.up,-90,details,true,smooth);
            Place("PolyKitChildRoom","Open_Book","Open Sketchbook",new(3.16f,.79f,1.40f),.39f,Vector3.right,25,details,false,null);
            Place("PolyKitChildRoom","Pen_Holder","Pencil Pot",new(3.48f,.79f,1.73f),.18f,Vector3.up,0,details,false,null);
            Place("PolyKitChildRoom","Colored_Pencil","Coloured Pencils",new(3.43f,.79f,1.01f),.3f,Vector3.right,0,details,false,null);
            Place("PolyKitChildRoom","Backpack_1","School Backpack",new(3.44f,0,.45f),.47f,Vector3.up,-75,details,true,porous);
            Place("QuaterniusHouseInterior","Bookshelf","Tall Bookcase — Vertical Route",new(.15f,0,4.15f),2.18f,Vector3.up,0,furniture,true,smooth);
            Place("QuaterniusHouseInterior","Shelf_2","Narrow Bookcase",new(1.32f,0,4.15f),2.18f,Vector3.up,0,furniture,true,smooth);
            var low=Place("KenneyFurniture","bookcaseOpenLow","Toy Cubby",new(-3.6f,0,-.7f),.72f,Vector3.up,90,furniture,true,rough);
            Tint(low,"wood",Mat("Toy Cabinet",Hex("D8BC93")));
            Place("PolyKitChildRoom","Art_Easel","Drawing Easel",new(-3.15f,0,-2.7f),1.15f,Vector3.up,120,furniture,true,rough);
            Place("QuaterniusHouseInterior","Houseplant_1","Window Plant",new(3.76f,1.09f,1.4f),.38f,Vector3.up,0,details,false,null);
            // Невысокая аквариумная тумба в углу; аквариум — декор без симуляции воды.
            var cabinet=Place("KenneyFurniture","sideTableDrawers","Aquarium Cabinet",new(3.68f,0,-2.9f),.8f,Vector3.up,90,furniture,true,smooth);
            Tint(cabinet,"wood",Mat("Furniture Maple",Hex("B89970")));
            Aquarium(new(3.68f,.8f,-2.9f));
            PopulateShelves();
        }

        private static void PopulateShelves()
        {
            var tall=GameObject.Find("Tall Bookcase — Vertical Route");
            var narrow=GameObject.Find("Narrow Bookcase");
            var cubby=GameObject.Find("Toy Cubby");
            PopulateBookcase(tall, -.15f, 4.15f);
            PopulateBookcase(narrow, 1.32f, 4.15f);
            Place("PolyKitChildRoom","Champion_Cup_Gold","Little Champion Trophy",new(1.32f,BoundsOf(narrow).max.y,4.15f),.22f,Vector3.up,0,details,false,null);
            float top=BoundsOf(cubby).max.y;
            Place("PolyKitChildRoom","Robot","Cubby Robot",new(-3.60f,top,-.95f),.25f,Vector3.up,90,details,false,null);
            Place("PolyKitChildRoom","Book_Set_2","Cubby Books",new(-3.60f,top,-.48f),.23f,Vector3.up,90,details,false,null);
        }

        private static void PopulateBookcase(GameObject bookcase,float x,float z)
        {
            var bounds=BoundsOf(bookcase);
            Physics.SyncTransforms();
            var collider=bookcase.GetComponentInChildren<MeshCollider>();
            var shelves=new SortedSet<float>();
            // Лучи из каждого промежутка находят реальные верхние поверхности полок.
            for(float y=bounds.min.y+.05f;y<bounds.max.y;y+=.04f)
                if(collider.Raycast(new Ray(new Vector3(x,y,z),Vector3.down),out var hit,.5f) && hit.normal.y>.9f)
                    shelves.Add(Mathf.Round(hit.point.y*1000f)/1000f);
            int index=0;
            foreach(float y in shelves)
            {
                if(y>bounds.max.y-.18f)continue;
                if(index%3!=1)
                    Place("PolyKitChildRoom","Book_Set_"+(index%3+1),bookcase.name+" Books "+index,new(x+(index%2)*.07f,y,z),.19f,Vector3.up,90,details,false,null);
                else if(index==1 && bounds.size.x>.9f)
                    Place("KenneyFurniture","bear","Bear on Lower Shelf",new(x+.49f,y,z),.21f,Vector3.up,180,details,false,null);
                index++;
            }
            if(index==0)throw new InvalidOperationException("Не найдены полки: "+bookcase.name);
        }

        private static void Toys()
        {
            Place("PolyKitChildRoom","Unicorn","Favourite Unicorn",new(-1.1f,.025f,-.55f),.29f,Vector3.up,135,details,true,rough);
            Place("PolyKitChildRoom","Basketball","Basketball",new(-2.3f,0,-.25f),.25f,Vector3.up,0,details,true,rough);
            Place("PolyKitChildRoom","Vintage_Airplane","Wooden Toy Airplane",new(.55f,.025f,-.82f),.5f,Vector3.forward,-15,details,true,rough);
            Place("PolyKitChildRoom","Rubik_Cube","Colour Cube",new(-1.05f,0,-1.65f),.16f,Vector3.up,20,details,true,smooth);
            Place("KenneyFurniture","cardboardBoxOpen","Toy Box — Future Movable Step",new(-2.7f,0,-1.48f),.48f,Vector3.up,15,details,true,rough);
            for(int i=0;i<6;i++)
            {
                var colors=new[]{Coral,Gold,Teal};
                var cube=Box("Wooden Play Block",new(.83f+(i<3?i*.14f:i<5?.07f+(i-3)*.14f:.14f),.07f+(i<3?0:i<5?.14f:.28f),.17f),Vector3.one*.14f,"Play Block "+i%3,colors[i%3],rough,details);
                // Слои стоят друг на друге, без случайного поворота.
            }
            // Декоративный провод настольной лампы.
            var cord=new GameObject("Desk Lamp Cord").AddComponent<LineRenderer>();
            cord.transform.SetParent(details);cord.sharedMaterial=Mat("Cord",Hex("4B5554"));cord.widthMultiplier=.012f;
            cord.positionCount=5;cord.SetPositions(new[]{new Vector3(3.40f,.79f,2.03f),new Vector3(3.65f,.79f,2.12f),new Vector3(3.7f,.62f,2.12f),new Vector3(3.72f,.17f,2.2f),new Vector3(3.97f,.17f,2.35f)});
            Box("Wall Socket",new(3.96f,.22f,2.35f),new(.025f,.12f,.1f),"Ivory Trim",Cream,rough,details);
        }

        private static void Aquarium(Vector3 floor)
        {
            var root=new GameObject("Decorative Aquarium").transform;root.SetParent(details);
            Box("Aquarium Water",floor+new Vector3(0,.2f,0),new(.72f,.35f,.37f),"Aquarium Water",Hex("77A8AD"),smooth,root);
            foreach(float y in new[]{.01f,.39f})Box("Aquarium Frame",floor+new Vector3(0,y,0),new(.8f,.045f,.43f),"Aquarium Frame",Hex("4F6869"),smooth,root);
            Box("Sand",floor+new Vector3(0,.055f,-.195f),new(.7f,.065f,.016f),"Aquarium Sand",Gold,null,root);
            for(int i=0;i<3;i++)
            {
                var fish=Sphere("Decorative Fish",floor+new Vector3(-.2f+i*.2f,.19f+(i%2)*.08f,-.193f),new(.1f,.047f,.018f),Mat("Goldfish",Coral),root);
                Sphere("Fish Eye",fish.transform.position+new Vector3(-.028f,.006f,-.011f),Vector3.one*.01f,Mat("Ink",Hex("334F52")),root);
            }
            var yaw=Quaternion.Euler(0,90,0);
            root.SetPositionAndRotation(floor-yaw*floor,yaw);
        }

        private static void WallArt()
        {
            // Постер из геометрии: без внешних текстур, вечерние горы и солнце.
            Box("Adventure Print Frame",new(-2.75f,2.12f,4.43f),new(1.18f,.9f,.045f),"Frame Maple",Hex("B08B63"),null,details);
            Box("Adventure Print Paper",new(-2.75f,2.12f,4.4f),new(1.08f,.8f,.01f),"Print Paper",Cream,null,details);
            Disc("Print Sun",new(-2.5f,2.29f,4.386f),.14f,Mat("Print Sun",Gold),details,Quaternion.Euler(90,0,0));
            Triangle("Print Hill One",new[]{new Vector3(-3.26f,1.75f,4.38f),new Vector3(-2.83f,2.32f,4.38f),new Vector3(-2.33f,1.75f,4.38f)},Mat("Print Teal",Teal),details);
            Triangle("Print Hill Two",new[]{new Vector3(-2.86f,1.75f,4.375f),new Vector3(-2.42f,2.12f,4.375f),new Vector3(-2.22f,1.75f,4.375f)},Mat("Print Coral",Coral),details);
            // Небольшая настенная гирлянда над кроватью.
            var line=new GameObject("Bunting String").AddComponent<LineRenderer>();line.transform.SetParent(details);
            line.sharedMaterial=Mat("Cord",Hex("4B5554"));line.widthMultiplier=.008f;line.positionCount=9;
            var points=new Vector3[9];for(int i=0;i<9;i++)points[i]=new Vector3(-3.65f+i*.36f,2.88f-.18f*Mathf.Sin(i/8f*Mathf.PI),4.36f);
            line.SetPositions(points);
            for(int i=0;i<8;i++)
            {
                var center=(points[i]+points[i+1])*.5f;
                Triangle("Bunting Flag",new[]{center+new Vector3(-.1f,0,0),center+new Vector3(.1f,0,0),center+new Vector3(0,-.19f,0)},Mat("Flag "+i%3,i%3==0?Coral:i%3==1?Gold:Cream),details);
            }
            var clock=Place("PolyKitChildRoom","Clock","Wall Clock",new(2.2f,2.24f,4.39f),.34f,Vector3.up,90,details,false,null);
            Disc("Clock Face",new(2.2f,2.41f,4.32f),.145f,Mat("Warm Cotton",Cream),details,Quaternion.Euler(90,0,0));
            for(int i=0;i<12;i++)
            {
                float a=i*Mathf.PI/6;
                var tick=Box("Clock Tick",new(2.2f+Mathf.Sin(a)*.122f,2.41f+Mathf.Cos(a)*.122f,4.315f),new(.009f,.021f,.004f),"Ink",Hex("334F52"),null,details);
                tick.transform.rotation=Quaternion.Euler(0,0,-i*30);
            }
            Box("Clock Minute Hand",new(2.2f,2.45f,4.305f),new(.009f,.09f,.006f),"Ink",Hex("334F52"),null,details);
            var hand=Box("Clock Hour Hand",new(2.225f,2.4f,4.3f),new(.065f,.012f,.006f),"Ink",Hex("334F52"),null,details);hand.transform.rotation=Quaternion.Euler(0,0,-25);
            // Две простые рамки с детскими рисунками на левой стене.
            for(int i=0;i<2;i++)
            {
                Box("Small Drawing Frame",new(-3.95f,1.62f+i*.5f,.2f+i*.5f),new(.035f,.38f,.3f),"Frame Maple",Hex("B08B63"),null,details);
                Box("Small Drawing Paper",new(-3.927f,1.62f+i*.5f,.2f+i*.5f),new(.01f,.33f,.25f),"Print Paper",Cream,null,details);
            }
            // Статичные звёзды над стеллажом.
            for(int i=0;i<7;i++)
                Sphere("Wall Star",new(-.6f+i*.38f,2.72f+.12f*Mathf.Sin(i*2),4.37f),new(.045f,.045f,.008f),Mat("Print Sun",Gold),details);
        }

        private static void Lighting()
        {
            var root=new GameObject("04 Lighting").transform;
            RenderSettings.ambientMode=AmbientMode.Trilight;
            RenderSettings.ambientSkyColor=Hex("CBD8D7")*.85f;
            RenderSettings.ambientEquatorColor=Hex("D6CBB9")*.8f;
            RenderSettings.ambientGroundColor=Hex("B09F87")*.6f;
            var sun=new GameObject("Warm Evening Sun").AddComponent<Light>();sun.transform.SetParent(root);
            sun.type=LightType.Directional;sun.intensity=1.65f;sun.color=Hex("FFDFC0");sun.shadows=LightShadows.Soft;
            sun.shadowStrength=.65f;sun.shadowBias=.025f;sun.shadowNormalBias=.12f;
            sun.transform.rotation=Quaternion.Euler(28,-62,0);
            Point("Ceiling Bounce",new(0,2.9f,0),Hex("FFE9CC"),3.5f,8,root);
            Point("Window Fill",new(3.5f,2.2f,1.4f),Hex("D2E6E9"),.6f,4,root);
            Point("Bedside Glow",new(-1.85f,.85f,3.65f),Hex("FFD19C"),.45f,1.8f,root);
            var profile=AssetDatabase.LoadAssetAtPath<VolumeProfile>(Art+"/RoomVolume.asset");
            if(!profile){profile=ScriptableObject.CreateInstance<VolumeProfile>();AssetDatabase.CreateAsset(profile,Art+"/RoomVolume.asset");}
            if(!profile.TryGet<Tonemapping>(out var tone))tone=profile.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.Neutral);
            if(!profile.TryGet<ColorAdjustments>(out var color))color=profile.Add<ColorAdjustments>(true);
            color.postExposure.Override(.15f);color.contrast.Override(5);color.saturation.Override(-8);
            var volume=new GameObject("Warm Room Volume").AddComponent<Volume>();volume.transform.SetParent(root);volume.isGlobal=true;volume.sharedProfile=profile;
            EditorUtility.SetDirty(profile);
            if(GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset pipeline)
            {
                pipeline.msaaSampleCount=4;
                EditorUtility.SetDirty(pipeline);
            }
        }

        private static void Point(string name,Vector3 position,Color color,float intensity,float range,Transform parent)
        {
            var light=new GameObject(name).AddComponent<Light>();light.transform.SetParent(parent);light.transform.position=position;
            light.type=LightType.Point;light.color=color;light.intensity=intensity;light.range=range;light.shadows=LightShadows.None;
        }

        private static GameObject Place(string pack,string asset,string name,Vector3 ground,float targetSize,Vector3 sizeAxis,float yaw,Transform parent,bool collision,SurfaceProfile profile)
        {
            var source=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Nook/Art/Furniture/"+pack+"/Prefabs/"+asset+".prefab");
            if(!source)throw new InvalidOperationException("Модель не найдена: "+asset);
            var go=(GameObject)PrefabUtility.InstantiatePrefab(source);go.name=name;go.transform.SetParent(parent);
            foreach(var t in go.GetComponentsInChildren<Transform>(true))t.gameObject.layer=0;
            var bounds=BoundsOf(go);
            float dimension=Vector3.Dot(bounds.size,sizeAxis);
            go.transform.localScale*=targetSize/dimension;
            // FBX Quaternius имеют корневой поворот -90° по X: сохраняем систему координат автора.
            go.transform.rotation=Quaternion.Euler(0,yaw,0)*go.transform.rotation;
            bounds=BoundsOf(go);go.transform.position+=ground-new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);
            if(profile)go.AddComponent<SurfaceSystem>().Configure(profile);
            if(collision)AddColliders(go,profile);
            return go;
        }

        private static void AddColliders(GameObject go,SurfaceProfile profile)
        {
            if(profile && !go.GetComponent<SurfaceSystem>())go.AddComponent<SurfaceSystem>().Configure(profile);
            foreach(var mesh in go.GetComponentsInChildren<MeshFilter>(true))
                if(mesh.sharedMesh && !mesh.GetComponent<Collider>())mesh.gameObject.AddComponent<MeshCollider>().sharedMesh=mesh.sharedMesh;
        }

        private static Bounds BoundsOf(GameObject go)
        {
            var rs=go.GetComponentsInChildren<MeshRenderer>(true);if(rs.Length==0)throw new InvalidOperationException(go.name+" без меша");
            var b=rs[0].bounds;foreach(var r in rs)b.Encapsulate(r.bounds);return b;
        }

        private static void Tint(GameObject go,string match,Material replacement)
        {
            foreach(var renderer in go.GetComponentsInChildren<MeshRenderer>())
                renderer.sharedMaterials=renderer.sharedMaterials.Select(m=>m.name.StartsWith(match+"_",StringComparison.Ordinal)?replacement:m).ToArray();
        }

        private static GameObject Box(string name,Vector3 position,Vector3 size,string material,Color color,SurfaceProfile profile,Transform parent)
        {
            var go=GameObject.CreatePrimitive(PrimitiveType.Cube);go.name=name;go.transform.SetParent(parent);
            go.transform.position=position;go.transform.localScale=size;go.GetComponent<Renderer>().sharedMaterial=Mat(material,color);
            if(profile){go.AddComponent<SurfaceSystem>().Configure(profile);go.tag=profile.Kind.ToString();}
            else Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }

        private static GameObject Sphere(string name,Vector3 position,Vector3 size,Material material,Transform parent)
        {
            var go=GameObject.CreatePrimitive(PrimitiveType.Sphere);go.name=name;go.transform.SetParent(parent);go.transform.position=position;go.transform.localScale=size;
            go.GetComponent<Renderer>().sharedMaterial=material;Object.DestroyImmediate(go.GetComponent<Collider>());return go;
        }

        private static void Disc(string name,Vector3 position,float radius,Material material,Transform parent,Quaternion rotation=default)
        {
            var go=GameObject.CreatePrimitive(PrimitiveType.Cylinder);go.name=name;go.transform.SetParent(parent);go.transform.position=position;
            go.transform.rotation=rotation==default?Quaternion.identity:rotation;go.transform.localScale=new(radius*2,.001f,radius*2);
            go.GetComponent<Renderer>().sharedMaterial=material;Object.DestroyImmediate(go.GetComponent<Collider>());
        }

        private static void Triangle(string name,Vector3[] vertices,Material material,Transform parent)
        {
            string path=Art+"/Meshes/"+name.Replace(" ","")+"_"+vertices[0].x.ToString("F3",System.Globalization.CultureInfo.InvariantCulture)+".asset";
            var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);if(!mesh){mesh=new Mesh();AssetDatabase.CreateAsset(mesh,path);}
            mesh.vertices=vertices;mesh.triangles=new[]{0,1,2};mesh.RecalculateNormals();mesh.RecalculateBounds();EditorUtility.SetDirty(mesh);
            var go=new GameObject(name);go.transform.SetParent(parent);go.AddComponent<MeshFilter>().sharedMesh=mesh;go.AddComponent<MeshRenderer>().sharedMaterial=material;
        }

        private static Material Mat(string name,Color color)
        {
            if(Materials.TryGetValue(name,out var cached))return cached;
            string path=Art+"/Materials/"+name.Replace(" ","")+".mat";
            var material=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!material){material=new Material(Shader.Find("Universal Render Pipeline/Lit"));AssetDatabase.CreateAsset(material,path);}
            material.SetColor("_BaseColor",color);material.SetFloat("_Smoothness",.16f);material.enableInstancing=true;
            EditorUtility.SetDirty(material);Materials[name]=material;return material;
        }

        private static Material Emissive(string name,Color color,float intensity)
        {
            var material=Mat(name,color);material.EnableKeyword("_EMISSION");material.SetColor("_EmissionColor",color*intensity);return material;
        }

        private static Color Hex(string html){ColorUtility.TryParseHtmlString("#"+html,out var c);return c;}

        /// <summary>Наводит Scene View на комнату; не меняет игровую XR-камеру.</summary>
        [MenuItem("Nook/Room/Frame Room")]
        public static void FrameRoom()
        {
            foreach(var name in new[]{"Front Wall","Left Wall","Ceiling","Front Picture Rail","Closed Bedroom Door"})
            {
                var go=GameObject.Find(name);if(go)SceneVisibilityManager.instance.Show(go,true);
            }
            if(SceneView.lastActiveSceneView)
            {
                SceneView.lastActiveSceneView.drawGizmos=false;
                SceneView.lastActiveSceneView.LookAt(new Vector3(0,.8f,.5f),Quaternion.Euler(28,35,0),5.8f);
            }
        }

        /// <summary>Проверяет сцену на отсутствующие ссылки, профили опор и свободный старт.</summary>
        [MenuItem("Nook/Room/Validate Room")]
        public static void Validate()
        {
            Physics.SyncTransforms();
            var scene=SceneManager.GetActiveScene();
            var roots=scene.GetRootGameObjects();
            var renderers=roots.SelectMany(r=>r.GetComponentsInChildren<MeshRenderer>(true)).ToArray();
            var colliders=roots.SelectMany(r=>r.GetComponentsInChildren<Collider>(true)).ToArray();
            foreach(var r in renderers)
                if(r.sharedMaterials.Any(m=>!m||!m.shader||m.shader.name=="Hidden/InternalErrorShader"))throw new Exception("Материал: "+r.name);
            foreach(var c in colliders.Where(c=>c.gameObject.layer==0))
                if(c.GetComponentInParent<SurfaceSystem>()?.Profile==null)throw new Exception("Профиль опоры: "+c.name);
            var car=Object.FindFirstObjectByType<CarController>();
            if(!car||!car.GetComponentInChildren<XROrigin>())throw new Exception("Отсутствует машина/XR Origin");
            if(Physics.CheckBox(car.transform.position,new(.09f,.035f,.14f),Quaternion.identity,1,QueryTriggerInteraction.Ignore))throw new Exception("Старт перекрыт коллайдером");
            for(float z=-3.7f;z<-.9f;z+=.2f)
                if(Physics.CheckBox(new(-.25f,.12f,z),new(.1f,.04f,.14f),Quaternion.identity,1,QueryTriggerInteraction.Ignore))throw new Exception("Стартовый проезд перекрыт: "+z);
            if(roots.SelectMany(r=>r.GetComponentsInChildren<Transform>(true)).Any(t=>GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject)>0))throw new Exception("Missing script");
            Directory.CreateDirectory("docs/reports");
            File.WriteAllText("docs/reports/ROOM_VALIDATION.txt",$"Scene: {scene.path}\nMesh renderers: {renderers.Length}\nColliders: {colliders.Length}\nMissing materials/scripts: 0\nAll support colliders have SurfaceProfile: OK\nSpawn and initial 2.8 m corridor: clear\nCar and XR Origin: OK\n");
            Debug.Log("NOOK_ROOM_VALIDATION_OK renderers="+renderers.Length+" colliders="+colliders.Length);
        }

        /// <summary>Сохраняет обзор и вид из кабины; временный разрез не сохраняется в сцену.</summary>
        [MenuItem("Nook/Room/Capture Room")]
        public static void Capture()
        {
            var hidden=new List<Renderer>();
            foreach(var name in new[]{"Front Wall","Left Wall","Ceiling","Front Picture Rail","Closed Bedroom Door"})
            {
                var go=GameObject.Find(name);if(go){var r=go.GetComponent<Renderer>();if(r&&r.enabled){r.enabled=false;hidden.Add(r);}}
            }
            var camera=new GameObject("Temporary Room Overview").AddComponent<Camera>();
            camera.transform.position=new(-8.8f,7.5f,-10.8f);camera.transform.LookAt(new Vector3(0,.8f,.2f));
            camera.fieldOfView=45;camera.nearClipPlane=.02f;camera.farClipPlane=60;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Hex("D9D9CE");
            camera.GetUniversalAdditionalCameraData().renderPostProcessing=true;
            try{CaptureCamera(camera,"docs/reports/evidence/Room-overview.png");}
            finally{Object.DestroyImmediate(camera.gameObject);foreach(var r in hidden)r.enabled=true;}
            var origin=Object.FindFirstObjectByType<XROrigin>();
            CaptureCamera(origin.Camera,"docs/reports/evidence/Room-cockpit.png");
            var car=Object.FindFirstObjectByType<CarController>();
            var closeup=new GameObject("Temporary Car Closeup").AddComponent<Camera>();
            closeup.transform.position=car.transform.TransformPoint(new Vector3(.34f,.2f,.4f));
            closeup.transform.LookAt(car.transform.TransformPoint(new Vector3(0,-.055f,0)));
            closeup.fieldOfView=38;closeup.nearClipPlane=.01f;
            closeup.GetUniversalAdditionalCameraData().renderPostProcessing=true;
            try{CaptureCamera(closeup,"docs/reports/evidence/Room-blue-car.png");}
            finally{Object.DestroyImmediate(closeup.gameObject);}
            Debug.Log("NOOK_ROOM_CAPTURE_OK");
        }

        /// <summary>Открывает сохранённую комнату для проверки расстановки и контрольных кадров.</summary>
        public static void InspectSavedLayout()
        {
            EditorSceneManager.OpenScene(ScenePath);
            Validate();
            Capture();
            var camera=new GameObject("Layout Review").AddComponent<Camera>();
            camera.clearFlags=CameraClearFlags.SolidColor;
            camera.backgroundColor=Hex("D9D9CE");
            camera.GetUniversalAdditionalCameraData().renderPostProcessing=true;
            try
            {
                camera.transform.position=new Vector3(1.1f,1.65f,2.4f);
                camera.transform.LookAt(new Vector3(3.35f,.9f,1.75f));
                CaptureCamera(camera,"docs/reports/evidence/Room-layout-desk.png");
                camera.transform.position=new Vector3(-.8f,1.8f,1.5f);
                camera.transform.LookAt(new Vector3(.7f,1.1f,4.12f));
                CaptureCamera(camera,"docs/reports/evidence/Room-layout-shelves.png");
                camera.transform.position=new Vector3(-.9f,1.65f,.4f);
                camera.transform.LookAt(new Vector3(-2.9f,.45f,2.6f));
                CaptureCamera(camera,"docs/reports/evidence/Room-layout-bed.png");
            }
            finally { Object.DestroyImmediate(camera.gameObject); }
        }

        private static void CaptureCamera(Camera camera,string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var rt=new RenderTexture(1600,1000,24){antiAliasing=4};var old=RenderTexture.active;var oldTarget=camera.targetTexture;
            try
            {
                camera.targetTexture=rt;camera.Render();RenderTexture.active=rt;
                var image=new Texture2D(1600,1000,TextureFormat.RGB24,false);
                image.ReadPixels(new Rect(0,0,1600,1000),0,0);image.Apply();File.WriteAllBytes(path,image.EncodeToPNG());Object.DestroyImmediate(image);
            }
            finally{camera.targetTexture=oldTarget;RenderTexture.active=old;rt.Release();Object.DestroyImmediate(rt);}
        }
    }
}
