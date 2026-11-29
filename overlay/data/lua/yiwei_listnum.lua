-- 一维输入法 · 顺序号补全
-- 写完「1.买菜」按回车，下一行自动补上「2.」。支持 1. 1、 1．  1) 和 （1）；
-- 只认本行开头是序号、且序号后至少有一个字的情况；方向键/退格/Esc 会让它忘掉当前行，避免误补。
-- 默认关闭：设置 → 输入习惯 → 顺序号补全（存在 yiwei/listnum.enabled 即开启）。
local P = {}

local function sep() return package.config:sub(1, 1) end

local function enabled(env)
  local now = os.time()
  if env.checked and now - env.checked < 3 then return env.on end
  env.checked = now
  local f = io.open(env.flag, "r")
  env.on = f ~= nil
  if f then f:close() end
  return env.on
end

-- 返回下一行要补的前缀；本行不是序号开头则返回 nil
local function next_prefix(line)
  local n, d, rest = line:match("^%s*(%d+)(%.)(.+)$")
  if not n then n, d, rest = line:match("^%s*(%d+)(、)(.+)$") end
  if not n then n, d, rest = line:match("^%s*(%d+)(．)(.+)$") end
  if n and #n <= 3 and rest:find("%S") then return tostring(tonumber(n) + 1) .. d end
  n, rest = line:match("^%s*（(%d+)）(.+)$")
  if n and #n <= 3 and rest:find("%S") then return "（" .. tostring(tonumber(n) + 1) .. "）" end
  n, rest = line:match("^%s*(%d+)%)(.+)$")
  if n and #n <= 3 and rest:find("%S") then return tostring(tonumber(n) + 1) .. ")" end
  return nil
end

function P.init(env)
  env.flag = rime_api.get_user_data_dir() .. sep() .. "yiwei" .. sep() .. "listnum.enabled"
  env.line = ""
  env.conn = env.engine.context.commit_notifier:connect(function(ctx)
    local t = ctx:get_commit_text()
    if t and #env.line < 400 then env.line = env.line .. t end
  end)
end

function P.fini(env)
  if env.conn then env.conn:disconnect() end
end

function P.func(key, env)
  if key:release() then return 2 end
  local ctx = env.engine.context
  if ctx:is_composing() then return 2 end
  local kc = key.keycode
  if kc == 0xff0d or kc == 0xff8d then -- Return / KP_Enter
    if key:ctrl() or key:alt() or key:shift() or not enabled(env) then env.line = ""; return 2 end
    local pre = next_prefix(env.line)
    env.line = ""
    if pre and not ctx:get_option("ascii_mode") then
      env.engine:commit_text("\n" .. pre)
      return 1
    end
    return 2
  end
  -- 方向键、Home/End、退格、Esc、Tab、Delete：光标可能动了，忘掉当前行
  if kc == 0xff08 or kc == 0xff1b or kc == 0xff09 or kc == 0xffff or (kc >= 0xff50 and kc <= 0xff58) then
    env.line = ""
  end
  -- 没有拼音时敲的数字、点、空格等直接进了应用（不走上屏通知），这里补记
  if kc >= 0x20 and kc <= 0x7e and not (key:ctrl() or key:alt() or key:super()) and #env.line < 400 then
    env.line = env.line .. string.char(kc)
  end
  return 2
end

return P
