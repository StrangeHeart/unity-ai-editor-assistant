using System.Collections.Generic;
using NUnit.Framework;
using UnityAiAssistant.Editor.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace UnityAiAssistant.Editor.Tests
{
    /// <summary>
    /// W5-05：本地工具执行器（ToolExecutor）端到端测试——在独立的临时场景（Additive 方式打开，不动用户当前场景）里
    /// 真实创建物体并调用 <see cref="ToolExecutor.Execute"/>，验证：
    /// - 4 个工具的正常执行（批量改名、改属性、加组件、创建物体）；
    /// - 失败场景（找不到对象 / 组件 / 非法属性值 / 未知工具 / 参数解析失败）只报错、场景不变；
    /// - Undo：一次工具调用合成一个 Undo 组（<see cref="Undo.PerformUndo"/> 一次整体撤销），失败调用不留空 Undo 组。
    /// 每个用例在 SetUp 里准备只属于测试的空场景，TearDown 销毁测试期间新增的物体并清空撤销栈，测试结束不会影响用户场景。
    /// 注意：EditMode 测试运行器会先自己打开一个未保存的临时场景并设为激活场景，SetUp 直接复用该场景（不能再用
    /// Additive 方式新建，否则 Unity 会抛「Cannot create a new scene additively with an untitled scene unsaved.」）。
    /// </summary>
    public class ToolExecutorTests
    {
        private Scene _testScene;
        private Scene _originalScene;
        private bool _ownsTestScene;
        private readonly List<GameObject> _trackedObjects = new List<GameObject>();
        private HashSet<GameObject> _preExistingRoots = new HashSet<GameObject>();

        [SetUp]
        public void SetUp()
        {
            _trackedObjects.Clear();
            _originalScene = SceneManager.GetActiveScene();
            _ownsTestScene = false;

            // EditMode 测试运行器在整轮测试开始前会先打开一个未保存的临时场景并设为激活场景
            //（Test Framework 的 EditModeLauncher.OpenNewScene）。如果这里再调
            // EditorSceneManager.NewScene(..., NewSceneMode.Additive)，Unity 会抛
            // InvalidOperationException「Cannot create a new scene additively with an untitled scene unsaved.」
            // 所以：激活场景本身就是未保存的临时场景时直接拿它当测试场景（整轮测试结束后框架会恢复用户原场景）；
            // 只有激活场景是已保存场景（例如绕过运行器直接执行测试）时才自建 Additive 场景，并在 TearDown 里关闭。
            if (_originalScene.IsValid() && string.IsNullOrEmpty(_originalScene.path))
            {
                _testScene = _originalScene;
            }
            else
            {
                _testScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
                EditorSceneManager.SetActiveScene(_testScene);
                _ownsTestScene = true;
            }

            Assert.IsTrue(_testScene.IsValid() && _testScene.isLoaded, "测试场景未成功加载。");
            _preExistingRoots = new HashSet<GameObject>(_testScene.GetRootGameObjects());

            Track(CreateInTestScene("Cube"));
            Track(CreateInTestScene("Cube (1)"));
            Track(CreateInTestScene("Sphere"));
        }

        [TearDown]
        public void TearDown()
        {
            // 只清理测试期间新增的物体：SetUp 创建的（可能已被测试改名）+ 测试里通过 create_object 创建的（如 Player），
            // 保留运行器临时场景里原有的物体（如 Main Camera / Directional Light）以及用户原场景。
            List<GameObject> toDestroy = new List<GameObject>();
            for (int i = 0; i < _trackedObjects.Count; i++)
            {
                if (_trackedObjects[i] != null && !toDestroy.Contains(_trackedObjects[i]))
                {
                    toDestroy.Add(_trackedObjects[i]);
                }
            }

            if (_testScene.IsValid() && _testScene.isLoaded)
            {
                GameObject[] roots = _testScene.GetRootGameObjects();
                for (int i = 0; i < roots.Length; i++)
                {
                    if (roots[i] != null && !_preExistingRoots.Contains(roots[i]) && !toDestroy.Contains(roots[i]))
                    {
                        toDestroy.Add(roots[i]);
                    }
                }
            }

            for (int i = 0; i < toDestroy.Count; i++)
            {
                if (toDestroy[i] != null)
                {
                    Object.DestroyImmediate(toDestroy[i]);
                }
            }

            if (_ownsTestScene && _testScene.IsValid() && _testScene.isLoaded)
            {
                if (_originalScene.IsValid() && _originalScene.isLoaded && _originalScene != _testScene)
                {
                    EditorSceneManager.SetActiveScene(_originalScene);
                }

                EditorSceneManager.CloseScene(_testScene, true);
            }

            _trackedObjects.Clear();
            _preExistingRoots.Clear();

            // 清掉测试期间留在撤销栈里的记录：测试物体已销毁，不能留给用户按 Ctrl+Z。
            Undo.ClearAll();
        }

        private void Track(GameObject go)
        {
            if (go != null && !_trackedObjects.Contains(go))
            {
                _trackedObjects.Add(go);
            }
        }

        private GameObject CreateInTestScene(string name)
        {
            GameObject go = new GameObject(name);
            if (go.scene != _testScene)
            {
                SceneManager.MoveGameObjectToScene(go, _testScene);
            }

            return go;
        }

        /// <summary>只在测试临时场景的根物体里找（避免和用户原场景同名物体混淆）。</summary>
        private GameObject FindInTestScene(string name)
        {
            if (!_testScene.IsValid() || !_testScene.isLoaded)
            {
                return null;
            }

            GameObject[] roots = _testScene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i].name == name)
                {
                    return roots[i];
                }
            }

            return null;
        }

        private static ToolExecutionResult Execute(string toolName, string argumentsJson)
        {
            return ToolExecutor.Execute(new ToolCall("call_test", toolName, argumentsJson));
        }

        /// <summary>先刷新挂起的 Undo 记录再撤销最后一次操作（测试里同一帧连续调用时需要）。</summary>
        private static void UndoLastAction()
        {
            Undo.FlushUndoRecordObjects();
            Undo.PerformUndo();
        }

        // ---------- rename_objects ----------

        [Test]
        public void RenameObjects_AddsPrefixToMatchingObjectsOnly()
        {
            ToolExecutionResult result = Execute("rename_objects", "{\"keyword\":\"Cube\",\"prefix\":\"Prop_\"}");

            Assert.IsTrue(result.Success, result.Message);
            Assert.IsNotNull(FindInTestScene("Prop_Cube"));
            Assert.IsNotNull(FindInTestScene("Prop_Cube (1)"));
            Assert.IsNull(FindInTestScene("Cube"));
            Assert.IsNotNull(FindInTestScene("Sphere"));
            Assert.AreEqual(2, result.Affected.Count);
            StringAssert.Contains("已将 2 个物体改名", result.Message);
            StringAssert.Contains("Cube → Prop_Cube", result.Message);
        }

        [Test]
        public void RenameObjects_SkipsAlreadyPrefixedObjects()
        {
            Assert.IsTrue(Execute("rename_objects", "{\"keyword\":\"Cube\",\"prefix\":\"Prop_\"}").Success);

            ToolExecutionResult second = Execute("rename_objects", "{\"keyword\":\"Cube\",\"prefix\":\"Prop_\"}");

            Assert.IsTrue(second.Success, second.Message);
            StringAssert.Contains("没有需要改名的物体", second.Message);
            StringAssert.Contains("已带前缀", second.Message);
            Assert.AreEqual(0, second.Affected.Count);
            Assert.IsNotNull(FindInTestScene("Prop_Cube"));
            Assert.IsNull(FindInTestScene("Prop_Prop_Cube"));
        }

        [Test]
        public void RenameObjects_NoMatch_FailsWithoutChangingScene()
        {
            ToolExecutionResult result = Execute("rename_objects", "{\"keyword\":\"Wall\",\"prefix\":\"Prop_\"}");

            Assert.IsFalse(result.Success);
            StringAssert.Contains("没有名称包含「Wall」的物体", result.Message);
            StringAssert.Contains("未做任何修改", result.Message);
            Assert.IsNotNull(FindInTestScene("Cube"));
            Assert.IsNotNull(FindInTestScene("Cube (1)"));
        }

        [Test]
        public void RenameObjects_UndoRestoresAllNamesInOneStep()
        {
            Assert.IsTrue(Execute("rename_objects", "{\"keyword\":\"Cube\",\"prefix\":\"Prop_\"}").Success);

            UndoLastAction();

            Assert.IsNotNull(FindInTestScene("Cube"));
            Assert.IsNotNull(FindInTestScene("Cube (1)"));
            Assert.IsNull(FindInTestScene("Prop_Cube"));
            Assert.IsNull(FindInTestScene("Prop_Cube (1)"));
        }

        // ---------- set_property ----------

        [Test]
        public void SetProperty_StaticTrue_AndUndoRestoresFalse()
        {
            ToolExecutionResult result = Execute("set_property", "{\"name\":\"Cube\",\"property\":\"static\",\"value\":\"true\"}");

            Assert.IsTrue(result.Success, result.Message);
            Assert.IsTrue(FindInTestScene("Cube").isStatic);
            StringAssert.Contains("已把「Cube」的 static 设为 true", result.Message);

            UndoLastAction();

            Assert.IsFalse(FindInTestScene("Cube").isStatic);
        }

        [Test]
        public void SetProperty_PositionX_UpdatesTransform()
        {
            ToolExecutionResult result = Execute("set_property", "{\"name\":\"Cube\",\"property\":\"position.x\",\"value\":\"3.5\"}");

            Assert.IsTrue(result.Success, result.Message);
            Assert.AreEqual(3.5f, FindInTestScene("Cube").transform.position.x, 0.0001f);
        }

        [Test]
        public void SetProperty_MissingObject_FailsWithoutChangingScene()
        {
            ToolExecutionResult result = Execute("set_property", "{\"name\":\"Wall\",\"property\":\"static\",\"value\":\"true\"}");

            Assert.IsFalse(result.Success);
            StringAssert.Contains("找不到名为「Wall」的物体", result.Message);
            StringAssert.Contains("未做任何修改", result.Message);
            Assert.IsFalse(FindInTestScene("Cube").isStatic);
        }

        [Test]
        public void SetProperty_InvalidValues_FailWithoutChangingScene()
        {
            ToolExecutionResult badBool = Execute("set_property", "{\"name\":\"Cube\",\"property\":\"static\",\"value\":\"yes\"}");
            Assert.IsFalse(badBool.Success);
            StringAssert.Contains("应为 true 或 false", badBool.Message);
            Assert.IsFalse(FindInTestScene("Cube").isStatic);

            ToolExecutionResult badLayer = Execute("set_property", "{\"name\":\"Cube\",\"property\":\"layer\",\"value\":\"99\"}");
            Assert.IsFalse(badLayer.Success);
            StringAssert.Contains("0~31", badLayer.Message);
            Assert.AreEqual(0, FindInTestScene("Cube").layer);

            ToolExecutionResult badTag = Execute("set_property", "{\"name\":\"Cube\",\"property\":\"tag\",\"value\":\"NoSuchTag_AiTest\"}");
            Assert.IsFalse(badTag.Success);
            StringAssert.Contains("未在 Tag Manager 中定义", badTag.Message);
            Assert.AreEqual("Untagged", FindInTestScene("Cube").tag);

            ToolExecutionResult badNumber = Execute("set_property", "{\"name\":\"Cube\",\"property\":\"position.x\",\"value\":\"abc\"}");
            Assert.IsFalse(badNumber.Success);
            StringAssert.Contains("应为数字", badNumber.Message);
            Assert.AreEqual(0f, FindInTestScene("Cube").transform.position.x, 0.0001f);
        }

        [Test]
        public void SetProperty_UnsupportedProperty_FailsInParse()
        {
            ToolExecutionResult result = Execute("set_property", "{\"name\":\"Cube\",\"property\":\"color\",\"value\":\"red\"}");

            Assert.IsFalse(result.Success);
            StringAssert.Contains("参数 property 只能是", result.Message);
            StringAssert.Contains("未做任何修改", result.Message);
            Assert.IsNotNull(FindInTestScene("Cube"));
        }

        // ---------- add_component ----------

        [Test]
        public void AddComponent_AddsRigidbody_AndUndoRemovesIt()
        {
            ToolExecutionResult result = Execute("add_component", "{\"name\":\"Sphere\",\"component\":\"Rigidbody\"}");

            Assert.IsTrue(result.Success, result.Message);
            Assert.IsNotNull(FindInTestScene("Sphere").GetComponent<Rigidbody>());
            StringAssert.Contains("已给「Sphere」添加组件 Rigidbody", result.Message);

            UndoLastAction();

            Assert.IsNull(FindInTestScene("Sphere").GetComponent<Rigidbody>());
        }

        [Test]
        public void AddComponent_ExistingComponent_DoesNotDuplicate()
        {
            Assert.IsTrue(Execute("add_component", "{\"name\":\"Sphere\",\"component\":\"Rigidbody\"}").Success);

            ToolExecutionResult second = Execute("add_component", "{\"name\":\"Sphere\",\"component\":\"Rigidbody\"}");

            Assert.IsTrue(second.Success, second.Message);
            StringAssert.Contains("未重复添加", second.Message);
            Assert.AreEqual(1, FindInTestScene("Sphere").GetComponents<Rigidbody>().Length);
        }

        [Test]
        public void AddComponent_UnknownComponent_FailsWithoutChangingScene()
        {
            ToolExecutionResult result = Execute("add_component", "{\"name\":\"Sphere\",\"component\":\"NoSuchComponent_AiTest\"}");

            Assert.IsFalse(result.Success);
            StringAssert.Contains("找不到组件类型「NoSuchComponent_AiTest」", result.Message);
            StringAssert.Contains("未做任何修改", result.Message);
            Assert.AreEqual(1, FindInTestScene("Sphere").GetComponents<Component>().Length);
        }

        [Test]
        public void AddComponent_MissingObject_Fails()
        {
            ToolExecutionResult result = Execute("add_component", "{\"name\":\"Wall\",\"component\":\"Rigidbody\"}");

            Assert.IsFalse(result.Success);
            StringAssert.Contains("找不到名为「Wall」的物体", result.Message);
        }

        // ---------- create_object ----------

        [Test]
        public void CreateObject_Primitive_SetsNameAndPosition_AndUndoDestroysIt()
        {
            ToolExecutionResult result = Execute("create_object", "{\"prefabName\":\"Cube\",\"name\":\"Player\",\"position\":[0,1,0]}");

            Assert.IsTrue(result.Success, result.Message);
            GameObject created = FindInTestScene("Player");
            Assert.IsNotNull(created);
            Assert.AreEqual(new Vector3(0f, 1f, 0f), created.transform.position);
            StringAssert.Contains("已在场景中创建 Cube「Player」", result.Message);
            CollectionAssert.Contains(result.Affected, "Player");

            UndoLastAction();

            Assert.IsNull(FindInTestScene("Player"));
        }

        [Test]
        public void CreateObject_UnknownPrefab_FailsWithoutCreating()
        {
            ToolExecutionResult result = Execute("create_object", "{\"prefabName\":\"WallPrefab\",\"name\":\"Wall\",\"position\":[0,0,0]}");

            Assert.IsFalse(result.Success);
            StringAssert.Contains("prefabName 只支持内置几何体", result.Message);
            Assert.IsNull(FindInTestScene("Wall"));
        }

        // ---------- 解析失败 / 未知工具 / Undo 组 ----------

        [Test]
        public void UnknownTool_FailsWithoutChangingScene()
        {
            ToolExecutionResult result = Execute("delete_all", "{}");

            Assert.IsFalse(result.Success);
            StringAssert.Contains("未知工具：delete_all", result.Message);
            StringAssert.Contains("未做任何修改", result.Message);
            Assert.IsNotNull(FindInTestScene("Cube"));
        }

        [Test]
        public void InvalidArguments_FailWithoutChangingScene()
        {
            ToolExecutionResult notJson = Execute("rename_objects", "not json");
            Assert.IsFalse(notJson.Success);
            StringAssert.Contains("参数应为 JSON 对象", notJson.Message);

            ToolExecutionResult emptyKeyword = Execute("rename_objects", "{\"keyword\":\"  \",\"prefix\":\"Prop_\"}");
            Assert.IsFalse(emptyKeyword.Success);
            StringAssert.Contains("参数 keyword 不能为空", emptyKeyword.Message);
            Assert.IsNotNull(FindInTestScene("Cube"));
        }

        [Test]
        public void FailedOperation_DoesNotLeaveEmptyUndoGroup()
        {
            Assert.IsTrue(Execute("rename_objects", "{\"keyword\":\"Cube\",\"prefix\":\"Prop_\"}").Success);
            Assert.IsFalse(Execute("set_property", "{\"name\":\"Wall\",\"property\":\"static\",\"value\":\"true\"}").Success);

            // 失败调用回滚了自己的空 Undo 组，所以一次撤销应当直接撤销上一次成功的改名。
            UndoLastAction();

            Assert.IsNotNull(FindInTestScene("Cube"));
            Assert.IsNotNull(FindInTestScene("Cube (1)"));
            Assert.IsNull(FindInTestScene("Prop_Cube"));
        }
    }
}
