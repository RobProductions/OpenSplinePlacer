using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Splines;

namespace RobProductions.OpenSplinePlacer.Runtime
{
	public class OSPSplinePlacer : MonoBehaviour
	{
		private SplineContainer splineContainer;
		public OSPSplineObjectSet splineObjectSet;

		[System.Serializable]
		public class SplinePlacerStats
		{
			[Header("Spawning")]
			public int randomSeedValue = 500;
			public float additionalObjectSpacing = 0.0f;
			public bool ignoreDestroyChildrenOnGenerate = false;

			[Header("Limits")]
			public int maxContainerSpawnCount = 1000;

			[Header("Logging")]
			public bool logObjectGeneration = true;
		}

		public SplinePlacerStats stats = new SplinePlacerStats();

		void Awake()
		{

		}

		//INIT

		/// <summary>
		/// Get needed references for placer operations.
		/// </summary>
		void TryGatherReferences()
		{
			if(splineContainer == null)
			{
				splineContainer = GetComponent<SplineContainer>();
			}
		}

		//USER FUNCTIONS

#if UNITY_EDITOR
		[UnityEditor.ShortcutManagement.Shortcut("Open Spline Placer/Generate Spline Objects", KeyCode.O, UnityEditor.ShortcutManagement.ShortcutModifiers.Shift)]
		public static void EditorGenerateSplineObjectsOnChildren()
		{
			foreach (GameObject thisObject in UnityEditor.Selection.gameObjects)
			{
				var instancingGroups = thisObject.GetComponentsInChildren<OSPSplinePlacer>();
				foreach (OSPSplinePlacer thisGroup in instancingGroups)
				{
					if (!thisGroup.gameObject.activeInHierarchy)
					{
						continue;
					}

					thisGroup.UserGenerateSplineObjects();
				}
			}
		}
#endif

		/// <summary>
		/// Start the destruction of children objects
		/// to clear space for new objects to be generated.
		/// </summary>
		[ContextMenu("Destroy Children Objects")]
		public void UserDestroyChildrenObjects()
		{
#if UNITY_EDITOR
			if (!Application.isPlaying)
			{
				UnityEditor.Undo.RegisterCompleteObjectUndo(gameObject, "Spline Placer: Destroy Children Objects");
			}
#endif

			DestroyChildrenObjects();
		}

		/// <summary>
		/// Destroy children objects (if settings permit)
		/// and start the spline object generation function
		/// based on the object group and stats set up on this placer component.
		/// </summary>
		[ContextMenu("Generate Spline Objects")]
		public void UserGenerateSplineObjects()
		{
#if UNITY_EDITOR
			if(!Application.isPlaying)
			{
				UnityEditor.Undo.RegisterCompleteObjectUndo(gameObject, "Spline Placer: Generate Spline Objects");
			}
#endif

			if(!stats.ignoreDestroyChildrenOnGenerate)
			{
				DestroyChildrenObjects();
			}
			GenerateSplineContainerObjects();
		}

		//OBJECT MANAGEMENT

		/// <summary>
		/// Iterate through all children of this placer object
		/// and destroy them so we can make room for a new generation.
		/// </summary>
		void DestroyChildrenObjects()
		{
			for(int i = transform.childCount - 1; i >= 0; i--)
			{
				PlacerDestroyObject(transform.GetChild(i).gameObject);
			}
		}

		void PlacerDestroyObject(GameObject objectToDestroy)
		{
#if UNITY_EDITOR
			if (Application.isPlaying)
			{
				Destroy(objectToDestroy);
			}
			else
			{
				UnityEditor.Undo.DestroyObjectImmediate(objectToDestroy);
			}
#else
			Destroy(objectToDestroy);
#endif
		}

		//SPLINE PLACEMENT

		/// <summary>
		/// Generate objects for each spline contained
		/// in the spline container - a spline container
		/// can hold multiple child splines.
		/// </summary>
		void GenerateSplineContainerObjects()
		{
			//Attempt to initialize needed references
			TryGatherReferences();

			if (splineContainer == null)
			{
				Debug.Log("OSP: Spline Container was null in GenerateSplineObjects()!", gameObject);
				return;
			}

			//Create random class
			System.Random randomClass = new System.Random(stats.randomSeedValue);

			//Create visual spline if needed
			SplineContainer visualSplineComponent = null;
			if(splineObjectSet.spawningParams.generateVisualSpline)
			{
				visualSplineComponent = CreateVisualSpline();
			}

			//Iterate through all sub splines
			int totalObjectsCount = 0;
			foreach(Spline thisSpline in splineContainer.Splines)
			{
				totalObjectsCount += GenerateSplineTargetObjects(thisSpline, visualSplineComponent, randomClass);
			}

			//Add components to the visual spline
			if(visualSplineComponent != null)
			{
				if (splineObjectSet.spawningParams.visualSplineComponents.HasFlag(OSPSplineObjectSet.VisualSplineComponent.SplineExtrude))
				{
					visualSplineComponent.gameObject.AddComponent(typeof(SplineExtrude));

					var splineExtrude = visualSplineComponent.GetComponent<SplineExtrude>();

					splineExtrude.enabled = false;

					splineExtrude.RebuildOnSplineChange = splineObjectSet.spawningParams.extrudeRebuildOnChange;
					splineExtrude.Capped = splineObjectSet.spawningParams.extrudeGeometryCapped;
					splineExtrude.Radius = splineObjectSet.spawningParams.extrudeGeometryRadius;
					splineExtrude.SegmentsPerUnit = splineObjectSet.spawningParams.extrudeGeometrySegmentsPerUnit;
					splineExtrude.FlipNormals = splineObjectSet.spawningParams.extrudeGeometryFlipNormals;
					splineExtrude.Sides = splineObjectSet.spawningParams.extrudeShapeSides;
					
					//A lot of jank has to happen here because Sides won't update in the component for some reason.
					//I believe the Splines package itself has a flaw requiring us to use SerializedProperty and
					//reach into the m_Sides nested within m_Shape (Editor only). That means this may not work if called in build,
					//but a workaround for in-game use cases could be copying in a pre-existing Extrude component with preset settings.
#if UNITY_EDITOR
					UnityEditor.SerializedObject splineExtrudeEditor = new UnityEditor.SerializedObject(splineExtrude);
					UnityEditor.SerializedProperty extrudeShapeProperty = splineExtrudeEditor.FindProperty("m_Shape");

					UnityEditor.SerializedProperty extrudeSidesProperty = extrudeShapeProperty?.FindPropertyRelative("m_Sides");
					if (extrudeSidesProperty != null)
					{
						extrudeSidesProperty.intValue = Mathf.Max(2, splineObjectSet.spawningParams.extrudeShapeSides);
					}

					splineExtrudeEditor.ApplyModifiedProperties();
					//UnityEditor.EditorUtility.SetDirty(splineExtrude);
#endif

					splineExtrude.enabled = true;
					splineExtrude.Rebuild();

					var splineRenderer = visualSplineComponent.GetComponent<MeshRenderer>();
					if(splineRenderer != null)
					{
						splineRenderer.material = splineObjectSet.spawningParams.visualSplineMaterial;
						splineRenderer.shadowCastingMode = splineObjectSet.spawningParams.visualSplineShadowCastMode;

#if UNITY_6000_0_OR_NEWER
						splineRenderer.rayTracingMode = splineObjectSet.spawningParams.visualSplineRayTracingMode;
#endif
					}
					else
					{
						Debug.Log("OSP: Visual Spline MeshRenderer was null in GenerateSplineContainerObjects()!");
					}
				}
			}

			//Finalize
			if(stats.logObjectGeneration)
			{
				Debug.Log("OSP: Successfully genarated spline objects! Count: " + totalObjectsCount, gameObject);
			}
		}

		int GenerateSplineTargetObjects(Spline splineTarget, SplineContainer visualSpline, System.Random randomClass)
		{
			if(splineContainer == null)
			{
				Debug.Log("OSP: Spline Container was null in GenerateSplineObjects()!", gameObject);
				return 0;
			}
			if(splineTarget == null)
			{
				Debug.Log("OSP: Spline Target was null in GenerateSplineObjects()!", gameObject);
				return 0;
			}
			if(splineObjectSet == null)
			{
				Debug.Log("OSP: SplineObjectSet was null in GenerateSplineObjects()! Assign it to the SplinePlacer!", gameObject);
				return 0;
			}

			//Traverse the spline and spawn objects along it
			float splineUnitLength = splineTarget.GetLength();

			bool useConnector = splineObjectSet.spawningParams.objectsBeforeConnectorInterval > 0;

			bool lastObjectWasConnector = false;
			List<GameObject> lastSpawnedObjects = new List<GameObject>();
			OSPSplineObjectSet.SplineObjectContainer lastObjectContainer = null;
			GameObject currentSpawnedBaseObject = null;
			GameObject lastSpawnedBaseObject = null;

			float objectsLengthTraverse = 0.0f;
			int placeObjectsBeforeConnectorCount = 0;
			int containerSpawnCount = 0;

			while (objectsLengthTraverse < splineUnitLength)
			{
				//Determine which type of object to spawn
				OSPSplineObjectSet.SplineObjectContainer[] containerList = splineObjectSet.spawningParams.splineObjectContainers;
				if(useConnector)
				{
					//We should consider connectors
					bool firstSpawn = (containerSpawnCount == 0);
					if(placeObjectsBeforeConnectorCount >= splineObjectSet.spawningParams.objectsBeforeConnectorInterval 
						|| (firstSpawn && splineObjectSet.spawningParams.connectorFirst))
					{
						//This is a connector object
						placeObjectsBeforeConnectorCount = 0;
						containerList = splineObjectSet.spawningParams.splineConnectorContainers;
						lastObjectWasConnector = true;
					}
					else
					{
						//This is a regular object, so increment the count
						placeObjectsBeforeConnectorCount++;
					}
				}

				//Time to spawn a new spline object!
				//Here we decide which spline object to spawn and its rotation
				OSPSplineObjectSet.SplineObjectContainer selectedContainer = splineObjectSet.GetRandomSplineObjectContainer(containerList, randomClass);
				OSPSplineObjectSpawner.DetermineSplineObjectRotation(selectedContainer.splineObject, randomClass, 
					out Quaternion objectModificationRotation, out float finalObjectLength);

				//Define lengths
				float halfObjectLength = finalObjectLength * 0.5f;
				float halfObjectPadding = splineObjectSet.spawningParams.objectPadding * 0.5f;

				//Increase traversal by half the object length to get a good starting point
				objectsLengthTraverse += halfObjectLength;
				objectsLengthTraverse += halfObjectPadding;

				//Calculate the spline time point via ratio (L + ratio)
				float splineTimePoint = Mathf.InverseLerp(0.0f, splineUnitLength, objectsLengthTraverse);
				if(splineTimePoint >= 1f)
				{
					//We exceeded the length of the spline
					//by increasing to half object length, so the next object
					//won't fit within the curve
					break;
				}

				//Then actually spawn the object at the traversal point on the spline
				lastSpawnedObjects = OSPSplineObjectSpawner.SpawnSplineObjectOnSplinePoint(selectedContainer.splineObject, splineTarget, splineTimePoint,
					transform, objectModificationRotation, randomClass);
				if(lastSpawnedObjects.Count > 0)
				{
					currentSpawnedBaseObject = lastSpawnedObjects[0];
				}
				else
				{
					Debug.Log("OSP: No base object was created in GenerateSplineObjects()!", gameObject);
				}

				//Now that we have a container, check last to add new visual spline connections
				if (visualSpline != null && lastObjectContainer != null && currentSpawnedBaseObject != null && lastSpawnedBaseObject != null)
				{
					for (int i = 0; i < selectedContainer.splineObject.spawningParams.visualSplinePositions.Length; i++)
					{
						var thisSplinePos = selectedContainer.splineObject.GetVisualSplinePosition(i);
						var lastSplinePos = lastObjectContainer.splineObject.GetVisualSplinePosition(i);

						if (lastSplinePos != null)
						{
							//Create a new spline from the two points
							Vector3 worldNextPos = currentSpawnedBaseObject.transform.TransformPoint(thisSplinePos.previousConnectionOffset);
							Vector3 relativeNextPos = visualSpline.transform.InverseTransformPoint(worldNextPos);

							Vector3 worldLastPos = lastSpawnedBaseObject.transform.TransformPoint(lastSplinePos.nextConnectionOffset);
							Vector3 relativeLastPos = visualSpline.transform.InverseTransformPoint(worldLastPos);

							Spline newSpline = new Spline(2, false);
							newSpline.Clear();
							newSpline.Add(new BezierKnot(relativeLastPos));
							newSpline.Add(new BezierKnot(relativeNextPos));

							visualSpline.AddSpline(newSpline);
						}
					}
				}

				//Set the last container for next loop
				lastObjectContainer = selectedContainer;
				lastSpawnedBaseObject = currentSpawnedBaseObject;

				//Increase raversal length for next container
				objectsLengthTraverse += halfObjectLength;
				objectsLengthTraverse += halfObjectPadding;
				objectsLengthTraverse += stats.additionalObjectSpacing;

				//Increase spawn count
				containerSpawnCount++;

				//Fallback break for too many objects
				if (containerSpawnCount >= stats.maxContainerSpawnCount)
				{
					Debug.Log("OSP: Container Spawn limit exceeded! " + stats.maxContainerSpawnCount, gameObject);
					break;
				}
			}

			//If we shouldn't end on connector, destroy the last one
			if(lastObjectWasConnector && splineObjectSet.spawningParams.avoidEndOnConnector)
			{
				for(int i = lastSpawnedObjects.Count - 1; i >= 0; i--)
				{
					PlacerDestroyObject(lastSpawnedObjects[i]);
					containerSpawnCount--;
				}
			}

			return containerSpawnCount;
		}

		SplineContainer CreateVisualSpline()
		{
			//Create the object
			var visualSplineObject = OSPSplineObjectSpawner.SpawnVisualSplineObject();

			//Set transform
			visualSplineObject.transform.SetParent(transform);
			visualSplineObject.transform.localPosition = Vector3.zero;
			visualSplineObject.transform.localRotation = Quaternion.identity;

			return visualSplineObject.GetComponent<SplineContainer>();
		}
	}
}