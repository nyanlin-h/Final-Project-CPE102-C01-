using System;
using System.Collections.Generic;
using UnityEngine;

namespace KMUTT.ARNav
{
    /// <summary>
    /// JSON schema for Data/kmutt_cpe_floors.json (generated from kmutt_cpe_floors_10_11.obj).
    /// Coordinates are already converted to Unity space: x = OBJ X, y = OBJ Z (up), z = OBJ Y. Meters.
    /// </summary>
    [Serializable]
    public class MapBox
    {
        public string name;
        public Vector3 center;
        public Vector3 size;
        public int sourceIndex;
    }

    [Serializable]
    public class MapFloorData
    {
        public string name;     // "Floor_10"
        public int level;       // 10
        public float baseY;     // floor slab height in map space (m)
        public float height;    // storey wall height (m)
        public List<MapBox> walls = new List<MapBox>();
        public List<MapBox> zones = new List<MapBox>();   // room/corridor volumes (non-solid)
    }

    /// <summary>Pre-computed navigation node (traced from the floor plans). position is in map space.</summary>
    [Serializable]
    public class MapNode
    {
        public string nodeId;
        public string displayName;
        public string type;          // NavNodeType name: Waypoint, Room, Stairs, Elevator…
        public int floor;
        public Vector3 position;
        public bool isDestination;
        public string transitionGroup;
        public bool auto;            // true = corridor/room waypoint, false = room / stairs / lift
        public List<Vector3> entrances = new List<Vector3>();   // rooms: points just outside each door (map space)
    }

    [Serializable]
    public class MapLink { public int a; public int b; }

    /// <summary>A physical sign used as a virtual anchor (room sign above a door, or a floor directory board).</summary>
    [Serializable]
    public class MapAnchor
    {
        public string anchorId;            // SIGN_F11_1114, DIR_F11_EAST
        public string referenceImageName;  // must match the XRReferenceImageLibrary entry, e.g. sign_1114
        public string kind;                // RoomSign | FloorDirectory
        public int floor;
        public string linkedNodeId;        // room / lift node this sign belongs to
        public string label;
        public Vector3 position;           // sign centre, map space
        public Vector3 normal;             // direction the sign faces (out of the wall)
        public float widthMeters;          // printed width of the sign
        public float imageRollDegrees;     // 90 for vertical signs
        public bool confirmed;             // position checked on site
    }

    [Serializable]
    public class MapData
    {
        public string source;
        public string units;
        public float metersPerPixel;
        public List<MapFloorData> floors = new List<MapFloorData>();
        public List<MapNode> nodes = new List<MapNode>();
        public List<MapLink> links = new List<MapLink>();
        public List<MapAnchor> anchors = new List<MapAnchor>();

        public static MapData FromJson(string json) => JsonUtility.FromJson<MapData>(json);
    }
}
