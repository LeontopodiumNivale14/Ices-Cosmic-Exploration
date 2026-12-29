using Dalamud.Interface;
using System;
using System.Collections.Generic;
using System.Text;

namespace ICE.Ui.MainUi.HelpFolder.Tips_Folder
{
    internal class ModeSelection
    {
        public static void Draw()
        {
            ImGui.TextWrapped("There is 4 different modes that exist currently (as of writing this) that all serve minorly differently functions.");
            ImGui.TextWrapped("Depending on what you want / what your goal is, these all serve all different functions.");

            if (ImGui.BeginTabBar("Mode Selection Info"))
            {
                if (ImGui.BeginTabItem("Standard"))
                {
                    StandardMode();
                    ImGui.EndTabItem();
                }

                if (ImGui.BeginTabItem("Relic Grind"))
                {
                    RelicGrind();
                    ImGui.EndTabItem();
                }

                if (ImGui.BeginTabItem("Leveling Mode"))
                {
                    LevelingMode();
                    ImGui.EndTabItem();
                }

                if (ImGui.BeginTabItem("Agenda Mode"))
                {
                    CosmicAgenda();
                    ImGui.EndTabItem();
                }

                ImGui.EndTabBar();
            }
        }

        private static void StandardMode()
        {
            ImGui.Dummy(new(0, 5));
            IceGui.Icon(FontAwesomeIcon.List, "Standard");
            ImGui.TextWrapped(
                "The most straightforward mode. Standard runs only the missions you have enabled, " +
                "for all of your classes — you pick what you want done, and it handles the rest.");
            ImGui.TextWrapped("This gives you full control over what missions to run, making it ideal for:");
            ImGui.BulletText("Score Farming — select specific high-value missions");
            ImGui.BulletText("Exp Grinding");
            ImGui.BulletText("Credit / Planetary Credits / Token farming");
            ImGui.TextWrapped(
                "Basic missions (Ranks D→A) start with the class you started on, and then go through your other classes. " +
                "Provisional missions (Weather, Timed, and Sequence) get picked up between missions for every class, " +
                "and it'll go to the other planets for them if you have MappingTheRealm. " +
                "Red Alerts are only for your class, unless you allow all classes for those.");
        }

        private static void RelicGrind()
        {
            ImGui.Dummy(new(0, 5));
            IceGui.Icon(FontAwesomeIcon.ArrowUpRightDots, "Relic Grind");

            ImGui.TextWrapped(
                "A mode designed to automate mission selection for relic progression with minimal intervention. " +
                "It scans all available missions, evaluates the experience each one provides, and picks whichever " +
                "yields the most for your current level.");
            ImGui.TextWrapped(
                "If you're high enough level to need the next rank category but haven't unlocked it yet " +
                "(e.g. Rank D completed but Rank C not yet unlocked), make sure to unlock it manually before starting.");
            ImGui.TextWrapped("Note: this mode does not swap planets for you. Each planet also has an exp cap:");
            ImGui.BulletText("Sinus   — Rank IV Max");
            ImGui.BulletText("Phaenna — Rank V Max");
            ImGui.BulletText("Oizys   — Rank VI Max");
            ImGui.BulletText("Auxesia - Rank VII Max");
            ImGui.TextWrapped("So make sure that you're on the correct planet to accomodate for the exp that you need" +
                "and to allow for completion your relic.");
        }

        public static void LevelingMode()
        {
            ImGui.Dummy(new(0, 5));
            IceGui.Icon(FontAwesomeIcon.Leaf, "Leveling Mode");

            ImGui.TextWrapped("A mode designed around selecting the best missions that give both the most experience, while also" +
                "choosing the missions that can be done the quickest. These are all completed on bronze completion (aka the fastest you can complete a mission)" +
                "because experience doesn't scale off of the level of turnin. Meaning if a mission gives 125% exp, it'll alwayws give that");

            ImGui.Dummy(new(0, 5));
            ImGui.Text("Crafters");
            ImGui.BulletText("Missions are selected with the lowest progress");
            ImGui.BulletText("Quality DOES NOT MATTER for these");
            ImGui.BulletText("YOU WILL NEED TO GO UNLOCK COLLECTABLES IN MOR DHONA AT LV. 50 IF YOU HAVEN'T ALREADY");
            ImGui.BulletText("You can get away with leveling up your gear at the following levels if you really wanna be stingy like me:");
            ImGui.BulletText("Lv. 10 -> 35 -> 52 -> 80");
            ImGui.BulletText("These are the points where I found i could just get away with, if you want to make it go faster absolutely can grab gear more often between but.");

            ImGui.Dummy(new(0, 5));
            ImGui.Text("Gathering");
            ImGui.BulletText("A bit more tedious, and defitenly not the fastest, but it's the safest so far.");
            ImGui.BulletText("Fisher has profiles already built into the plugin, and Btn/Min will auto set profiles to be able to turnin missions ASAP");
            ImGui.BulletText("You NEED to get gear more often here than crafters, about every 5-7 levels below lv 50, then about every 3 levels after");
        }

        public static void CosmicAgenda()
        {
            ImGui.Dummy(new(0, 5));
            IceGui.Icon(FontAwesomeIcon.ClipboardList, "Cosmic Agenda | Agenda Mode");

            ImGui.TextWrapped("This is the Goals tab on My Missions. You give it a list of goals, and it picks missions for those until all of them are done. " +
                "The goal on top is the one that decides which class + planet it's on. If a few missions are about as good for it, then it takes the one that also helps the goals below it.");
            ImGui.TextWrapped("This includes but not limited to:");
            ImGui.BulletText("Leveling selected classes to to a specific level");
            ImGui.BulletText("Farming specific classes scores to 500k");
            ImGui.BulletText("Completed relics on all classes");
            ImGui.BulletText("Getting enough cosmocredits, planet credits, or dronebits");
            ImGui.TextWrapped("Every goal is either on \"ICE picks\" or \"Only my missions\". The second one only takes missions that you've added. " +
                "A goal can have as many classes as you want. Those get done one at a time, and once one is done none of its missions get picked for that goal anymore.");
            ImGui.TextWrapped("If a goal can't run (no gearset, too low, nothing added, can't get to the planet...) then it gets skipped and the Goals tab says why. It tries again after the next mission.");
        }
    }
}
