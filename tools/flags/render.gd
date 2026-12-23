extends SceneTree
# Draws every SVG named in a list as a PNG of a given height; called by build.py:
#   godot --headless --path game --script <this file> -- <list> <height>
# Each line of the list is "from<TAB>to".

func _init() -> void:
	var args := OS.get_cmdline_user_args()
	var height := float(args[1])
	for line in FileAccess.get_file_as_string(args[0]).split("\n", false):
		var pair := line.strip_edges().split("\t")
		var svg := FileAccess.get_file_as_bytes(pair[0])
		var image := Image.new()
		if image.load_svg_from_buffer(svg, 1.0) != OK or image.get_height() == 0:
			print("cannot draw ", pair[0])
			continue
		var scale := height / image.get_height()
		image.load_svg_from_buffer(svg, scale)
		image.save_png(pair[1])
	quit()
