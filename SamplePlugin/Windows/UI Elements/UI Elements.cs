using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;

namespace PovPlus.Windows.UI_Elements
{
    internal class UI_Elements
    {

        // --------------------------------- FLOAT SLIDER ----------------------------------
        public static bool ResetSliderFloat(string id, ref float val, float min, float max, float reset, string format)
        {
            var save = false;

            ImGui.PushFont(UiBuilder.IconFont);
            if (ImGui.Button($"{FontAwesomeIcon.UndoAlt.ToIconString()}##{id}"))
            {
                val = reset;
                save = true;
            }
            ImGui.PopFont();

            ImGui.SameLine();
            ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X - 160 * ImGuiHelpers.GlobalScale);
            save |= ImGui.SliderFloat(id, ref val, min, max, format);

            return save;
        }




        public static bool ResetSliderInt(string id, ref int val, int min, int max, int reset, string format)
        {
            var save = false;

            ImGui.PushFont(UiBuilder.IconFont);
            if (ImGui.Button($"{FontAwesomeIcon.UndoAlt.ToIconString()}##{id}"))
            {
                val = reset;
                save = true;
            }
            ImGui.PopFont();

            ImGui.SameLine();
            ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X - 160 * ImGuiHelpers.GlobalScale);
            save |= ImGui.SliderInt(id, ref val, min, max, format);

            return save;
        }




        public static void ControlledSliderInt(string id, ref int val, int min, int max, int reset)
        {
            var save = true;


            if (ImGui.Button("-"))
            {
                if (val != min)
                {
                    val -= 1;
                }
            }

            ImGui.SameLine();

            if (ImGui.Button("+"))
            {
                if (val != max)
                {
                    val += 1;
                }
            }

            ImGui.SameLine();

            ImGui.SliderInt(id, ref val, min, max);



        }



    }
}
