--[[
hdr_auto.lua — 本地自定义（无上游）

RTX Video HDR 滤镜自动开关：
  1. 仅当【当前片源是 SDR】时挂载 @hdr:d3d11vpp=nvidia-true-hdr：
       auto：屏幕输出为 HDR（video-target-params.gamma == pq/hlg）时启用；
       on  ：强制启用（忽略屏幕检测，仍要求 SDR 片源）。
     HDR 片源绝不套该滤镜——RTX HDR 只做 SDR→HDR，对 HDR 片源二次转换会
     导致色彩异常高饱和（mpv issue #17800；本机 mpv 未包含 PR #18199 修复）。
     源判定只认真实元数据：PQ/HLG/ST2084、sig-peak、max-luma、max-cll/
     max-fall、max-pq-y/avg-pq-y、colormatrix=dolbyvision。BT.2020 primaries
     或“屏幕是 HDR”都不单独作为片源是 HDR 的证据；源信息未就绪时返回
     nil，want=false，不误开。
  2. 滤镜生效期间临时设置 inverse-tone-mapping=no、target-colorspace-hint=yes
     （WinUI composition 模式下 mpv 拿不到显示器信息，hint=auto 会使目标色域失效、
       交换链退回 sRGB，导致“检测到 HDR 但画面发白”；本机固定 yes，移除后恢复原值）。
  3. 右键菜单 / script-message 手动覆盖：
       script-message-to hdr_auto mode auto   # 自动检测（默认）
       script-message-to hdr_auto mode on     # 强制开启（仅 SDR 片源）
       script-message-to hdr_auto mode off    # 强制关闭
     当前模式写入 user-data/hdr-auto/mode 供菜单勾选显示。
  4. 诊断日志由设置层的 RTX HDR 诊断日志开关控制，默认关闭：
       script-message-to hdr_auto log yes|no  # 运行中即时开关
     日志只写判定字段与挂载/移除事件，不写媒体文件名。
  5. 本脚本不显示任何 HDR OSD：自动启停、强制模式、HDR 片源跳过、seek
     临时摘挂都只写日志，避免覆盖用户画面；其它脚本的 OSD 不受影响。

  注意：RTX Video HDR 需要系统已开启 HDR（Win11 自动 HDR）；与 VSR 兼容，
        vsr_auto 用 vf pre 保证 VSR 在 HDR 之前（先超分再转 HDR）。
]]

local msg = require("mp.msg")

local user_opt = {
	load = true,
	mode = "auto", -- auto|on|off
	log = false,   -- 诊断日志（hdr_auto.log），默认关闭；script-opts/hdr_auto.conf 可开
}
mp.options = require("mp.options")
mp.options.read_options(user_opt)

if user_opt.load == false then
	msg.info("脚本已被初始化禁用")
	return
end

local mode = user_opt.mode
if mode ~= "auto" and mode ~= "on" and mode ~= "off" then
	mode = "auto"
end

local updating = false
-- 窗口拖动缩放中（App 在 WM_ENTERSIZEMOVE/EXITSIZEMOVE 发布）
local window_resizing_hdr = false
local saved_opts = nil
local seek_suspended = false
local last_diag = ""

local function diag(...)
	if not user_opt.log then
		return
	end
	local dir = mp.get_property("config-dir") or ""
	local f = io.open(dir .. "/hdr_auto.log", "a")
	if f then
		f:write(os.date("%H:%M:%S"), " ", table.concat({ ... }, " "), "\n")
		f:close()
	end
end

local function vf_list()
	return mp.get_property_native("vf") or {}
end

local function has_hdr(vf)
	for _, f in ipairs(vf) do
		if f.label == "hdr" then
			return true
		end
	end
	return false
end

-- 当前显示目标是否处于 HDR 输出（HDR10 显示器 + Windows HDR 开启时 gamma=pq）
local function display_hdr()
	local tp = mp.get_property_native("video-target-params")
	if tp and tp.gamma then
		local g = tostring(tp.gamma):lower()
		if g == "pq" or g == "st2084" or g == "hlg" then
			return true
		end
		-- composition 模式下 gamma 常与输出配置不同步（srgb/unknown），
		-- 只有明确为 SDR 目标才判否，其余情况回退到 App 的显示器检测
		if g == "srgb" or g == "bt.709" or g == "709" then
			return false
		end
	end
	-- WinUI composition 渲染模式下拿不到 video-target-params，
	-- 回退到 App 写入的 user-data/mpvw/color-kind（DisplayColorKind.HDR）。
	--
	-- 必须用 get_property_native：字符串形式的 mp.get_property() 对 user-data
	-- 返回的是**带引号**的文本（"HDR"），与 "HDR" 比较永远为假，RTX HDR 因此
	-- 在 composition 模式下完全不会启用。
	return mp.get_property_native("user-data/mpvw/color-kind") == "HDR"
end

-- 当前片源是否为 HDR（只认真实元数据，不拿屏幕或 BT.2020 单独判断）
-- 返回 nil=参数未知（不挂载），false=明确 SDR，true=HDR
local function source_is_hdr()
	local gamma = mp.get_property("video-params/gamma")
	local sig_peak = mp.get_property_number("video-params/sig-peak")
	local max_luma = mp.get_property_number("video-params/max-luma")
	local max_cll = mp.get_property_number("video-params/max-cll")
	local max_fall = mp.get_property_number("video-params/max-fall")
	local max_pq = mp.get_property_number("video-params/max-pq-y")
	local avg_pq = mp.get_property_number("video-params/avg-pq-y")
	local matrix = mp.get_property("video-params/colormatrix")

	if gamma then
		local g = gamma:lower()
		if g == "pq" or g == "st2084" or g == "hlg" then
			return true
		end
	end
	-- 正证据优先：任何一项就足以说明这是 HDR 源，哪怕 gamma 还写成 auto。
	if sig_peak and sig_peak > 1.001 then
		return true
	end
	if max_luma and max_luma > 203 then
		return true
	end
	if max_cll and max_cll > 0 then
		return true
	end
	if max_fall and max_fall > 0 then
		return true
	end
	if (max_pq or 0) > 0 or (avg_pq or 0) > 0 then
		return true
	end
	if matrix and matrix:lower() == "dolbyvision" then
		return true
	end

	-- 没有正证据时，只有片源自己给出明确的 SDR 传输函数才判 SDR。
	-- primaries（bt.2020 也用于 HDR，bt.709 也用于 SDR）和输出屏幕都不算。
	-- gamma=auto/unknown/空 → 返回 nil，宁可不挂载也不误开。
	if gamma then
		local g = gamma:lower()
		if g == "bt.1886" or g == "srgb" or g == "bt.709"
			or g == "gamma2.2" or g == "gamma2.4" or g == "linear" then
			return false
		end
	end
	-- 具体 SDR 白点对也算：sig-peak 已知且不超过 1，max-luma 已知且不超过 203。
	if sig_peak and sig_peak <= 1.001 and max_luma and max_luma <= 203 then
		return false
	end

	return nil
end

local function set_mode_prop()
	mp.set_property("user-data/hdr-auto/mode", mode)
end

-- RTX HDR 生效期间需要配合的选项（issue #17800 的验证配置），退出时恢复
local function apply_hdr_opts(on)
	if on then
		if not saved_opts then
			saved_opts = {
				inverse = mp.get_property("inverse-tone-mapping"),
				hint = mp.get_property("target-colorspace-hint"),
			}
			mp.set_property("inverse-tone-mapping", "no")
			mp.set_property("target-colorspace-hint", "yes")
		end
	elseif saved_opts then
		if saved_opts.inverse ~= nil then
			mp.set_property("inverse-tone-mapping", saved_opts.inverse)
		end
		if saved_opts.hint ~= nil then
			mp.set_property("target-colorspace-hint", saved_opts.hint)
		end
		saved_opts = nil
	end
end

local function sync_hdr()
	if updating then
		return
	end
	updating = true

	local vf = vf_list()
	local has = has_hdr(vf)

	-- seek 期间保持 @hdr：每次 seek 摘挂会让整条链路重配置（进度条拖动的
	-- 卡顿来源），且 d3d11vpp 对 seek 本身是安全的。seek 结束后 sync_hdr
	-- 会再次运行，按最终状态重新判定。
	if seek_suspended then
		updating = false
		return
	end

	-- 窗口拖动缩放期间摘掉 @hdr：d3d11vpp 让每次链路重配置贵得多，
	-- 拖动结束后会自动重新挂载。
	if window_resizing_hdr then
		if has then
			mp.commandv("vf", "remove", "@hdr")
			msg.verbose("窗口缩放中，已移除 @hdr")
		end
		updating = false
		return
	end
	local video_no = mp.get_property("video") == "no"
	local src_hdr = source_is_hdr()
	local want = not video_no and not seek_suspended and src_hdr == false and
		(mode == "on" or (mode == "auto" and display_hdr()))
	local diag_line = "sync mode=" .. tostring(mode) ..
		" kind=" .. tostring(mp.get_property_native("user-data/mpvw/color-kind")) ..
		" gamma=" .. tostring(mp.get_property("video-params/gamma")) ..
		" peak=" .. tostring(mp.get_property_number("video-params/sig-peak")) ..
		" max=" .. tostring(mp.get_property_number("video-params/max-luma")) ..
		" src=" .. tostring(src_hdr) .. " want=" .. tostring(want) .. " has=" .. tostring(has) ..
		" dh=" .. tostring(display_hdr())
	if diag_line ~= last_diag then
		diag(diag_line)
		last_diag = diag_line
	end

	if want and not has then
		mp.commandv("vf", "append", "@hdr:d3d11vpp=nvidia-true-hdr")
		diag("vf", "appended @hdr")
		apply_hdr_opts(true)
		msg.info("SDR 片源" .. (display_hdr() and "，屏幕支持 HDR" or "（强制模式）") ..
			"，已挂载 RTX Video HDR 滤镜")
	elseif not want and has then
		mp.commandv("vf", "remove", "@hdr")
		diag("vf", "removed @hdr")
		if not seek_suspended then
			apply_hdr_opts(false)
		end
		local reason
		if seek_suspended then
			reason = "跳转/拖拽期间临时摘除"
		elseif src_hdr == true then
			reason = "HDR 片源无需 RTX HDR"
		elseif src_hdr == nil then
			reason = "片源信息未就绪"
		else
			reason = "屏幕不支持 HDR 或已关闭"
		end
		msg.info(reason .. "，已移除 RTX Video HDR 滤镜")
	elseif want and has then
		apply_hdr_opts(true)
	end

	-- 本脚本不显示任何 HDR OSD：HDR 片源跳过、自动/强制模式变化、seek 临时
	-- 摘挂都只写日志，避免用户画面被 HDR 提示覆盖；其它脚本的 OSD 不在这里管。
	updating = false
end

mp.observe_property("video-target-params", "native", sync_hdr)
-- NOTE: the first parameter must NOT be named "_": that would shadow the
-- translation helper that older revisions defined above, and _("...") inside
-- this callback then raises "attempt to call local '_' (a string value)". The
-- observer died on every color-kind change, so in composition mode - where
-- color-kind is the only way to tell that the display is HDR - sync_hdr() was
-- never reached and RTX Video HDR never engaged.
mp.observe_property("user-data/mpvw/color-kind", "native", function(_name, _val)
	sync_hdr()
end)
mp.observe_property("video-params", "native", sync_hdr)
-- The whole video-params object can be notified before the decoder has filled
-- gamma/sig-peak; in that window source_is_hdr() is "unknown" and the script
-- must not guess. These per-field observations are the second chance: when the
-- decoder publishes the actual transfer or HDR metadata, sync_hdr runs again
-- with the real values. Without them an SDR file could stay unmounted until
-- some unrelated property changed.
mp.observe_property("video-params/gamma", "native", sync_hdr)
mp.observe_property("video-params/sig-peak", "native", sync_hdr)
mp.observe_property("video-params/max-luma", "native", sync_hdr)
mp.observe_property("video-params/max-cll", "native", sync_hdr)
mp.observe_property("video-params/max-fall", "native", sync_hdr)
mp.observe_property("video-params/colormatrix", "native", sync_hdr)
mp.observe_property("vf", "native", sync_hdr)
mp.register_event("file-loaded", function()
	sync_hdr()
	-- A file whose metadata lands just after the event still gets one more
	-- look. sync_hdr reads current values and last_diag suppresses duplicates.
	mp.add_timeout(0.35, sync_hdr)
end)

-- 跳转/拖拽期间临时摘掉 @hdr：精确 seek 不再被 RTX HDR 拖慢，
-- 拖拽（ModernX 会暂停播放）期间保持摘除，恢复播放时挂回。
mp.observe_property("user-data/mpvw/window-resizing", "native", function(_, val)
	window_resizing_hdr = (val == true) or (val == "yes")
	sync_hdr()
end)
mp.observe_property("seeking", "native", function(_, val)
	if val == true then
		if not seek_suspended then
			seek_suspended = true
			sync_hdr()
		end
	elseif seek_suspended then
		-- Clear on the end of the seek even while paused. The old guard also
		-- required "not paused", so opening a file while paused (or pausing
		-- during a seek) left seek_suspended true; every later sync then
		-- returned before reading video-params, and the page kept a stale
		-- decision until playback resumed. A paused seek still has a final
		-- source state, and that is what sync_hdr must evaluate.
		seek_suspended = false
		sync_hdr()
	end
end)
mp.observe_property("pause", "native", function(_, val)
	if val == false and seek_suspended then
		seek_suspended = false
		sync_hdr()
	end
end)

mp.register_script_message("mode", function(new_mode)
	if new_mode ~= "auto" and new_mode ~= "on" and new_mode ~= "off" then
		msg.warn("未知模式: " .. tostring(new_mode))
		return
	end
	mode = new_mode
	set_mode_prop()
	sync_hdr()
	msg.info("RTX HDR 模式：" .. mode)
end)

-- 设置层的“RTX HDR 诊断日志”开关走这里，运行中即时生效。
mp.register_script_message("log", function(value)
	local v = tostring(value or ""):lower()
	local on = v == "yes" or v == "on" or v == "true" or v == "1"
	user_opt.log = on
	diag("log", on and "on" or "off")
	msg.info("RTX HDR 诊断日志：" .. (on and "on" or "off"))
end)

set_mode_prop()
diag("loaded", "mode=" .. tostring(mode),
	"kind=" .. tostring(mp.get_property_native("user-data/mpvw/color-kind")))
