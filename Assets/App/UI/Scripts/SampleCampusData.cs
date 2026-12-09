using System.Collections.Generic;

namespace KMUTT.App
{
    /// <summary>
    /// Extra facts about a room that only the backend can know. The UI hides each section when it is null.
    /// Plug the real API in by giving AppUI another IRoomInfoSource.
    /// </summary>
    public class RoomInfo
    {
        public string access;          // e.g. "Student ID Required"
        public string occupancy;       // e.g. "Quiet • 25% Full"
        public string scheduleNow;     // e.g. "Free Now until 16:00"
        public string scheduleNext;    // e.g. "Next: Senior Project Briefing at 16:00"
        public (string icon, string label)[] facilities; // icon = USS class from Icons.uss
    }

    public interface IRoomInfoSource
    {
        RoomInfo Get(string nodeId);
    }

    public class EventItem
    {
        public string building, floor, access, title, when;
        public string accessBg, accessInk;
        public string category;   // matches a hub filter
        public string nodeId;     // indoor map destination, or null when the place is not mapped
    }

    /// <summary>
    /// SAMPLE content copied from the Figma design so the screens look complete until the API exists.
    /// Nothing here is real campus data.
    /// </summary>
    public static class SampleCampusData
    {
        public static readonly string[] HubFilters = { "All", "Public / Visitors", "Student Only", "TCAS & Study" };
        public static readonly string[] MapFilters = { "All", "Buildings", "Study Spaces", "Lifts & Toilets", "Food" };

        public static readonly List<EventItem> Events = new()
        {
            new EventItem { building = "S2 / CB4", floor = "Fl. 10", access = "Public • All Welcome", accessBg = "#EAF7EF", accessInk = "#16845B",
                title = "ESIC Lab & Robotics Live Workshop", when = "09:00 – 16:00 • 12 spots left", category = "Public / Visitors", nodeId = "F10_ROOM_1013" },
            new EventItem { building = "LX Building", floor = "1st Fl.", access = "Student ID Only", accessBg = "#FFF3DD", accessInk = "#A66B13",
                title = "Free Exam Snacks & Late-Night Coffee", when = "12:00 – 18:00 • KMUTT Student Welfare", category = "Student Only" },
            new EventItem { building = "CB2", floor = "Fl. 3", access = "TCAS Applicants", accessBg = "#EFEDFC", accessInk = "#5E54AB",
                title = "Engineering TCAS Portfolio Interview", when = "08:30 – 15:30 • Check-in required", category = "TCAS & Study" },
        };

        /// <summary>
        /// "Recommended for You" in the Explore drawer. nodeId = an indoor map room (opens its preview, title comes from the map);
        /// null = a place that is not on the indoor map yet (title used as is).
        /// </summary>
        public static readonly (string nodeId, string title, string meta)[] Recommended =
        {
            ("F11_ROOM_1114", "Room 1114", "Quiet study • 25% full • Free until 16:00"),
            ("F10_ROOM_1013", "Room 1013", "ESIC Robotics workshop • 09:00 – 16:00"),
            ("F10_DEPARTMENT_HALL", "Department Hall", "Open House info desk • Fl. 10"),
            (null, "Learning Garden", "Outdoor • Shaded seating near LX"),
        };

        /// <summary>Saved places that are not on the indoor map (shown under the real saved rooms).</summary>
        public static readonly (string title, string meta)[] SavedOutdoor =
        {
            ("KMUTT Central Library", "Quiet Zone • Fl. 2"),
            ("Learning Garden", "Bangmod Campus • Outdoor"),
        };
    }

    /// <summary>The design's example values for Room 1114 only. Every other room shows just what the map knows.</summary>
    public class SampleRoomInfoSource : IRoomInfoSource
    {
        public RoomInfo Get(string nodeId)
        {
            if (nodeId != "F11_ROOM_1114") return null;
            return new RoomInfo
            {
                access = "Student ID Required",
                occupancy = "Quiet • 25% Full",
                scheduleNow = "Free Now until 16:00",
                scheduleNext = "Next: Senior Project Briefing at 16:00",
                facilities = new[] { ("i-icon-seats", "40 Seats"), ("i-icon-power", "Power Outlets"), ("i-icon-hours", "08:00–20:00"), ("i-icon-lift-access", "Lift Access") },
            };
        }
    }
}
