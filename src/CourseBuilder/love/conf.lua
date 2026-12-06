-- The course builder runs as a console tool: no window, no graphics, sound or input. love.image, love.filesystem and
-- love.timer stay on (LÖVE 11.5 opens a window only when both t.window and t.modules.window are set).
function love.conf(t)
  t.identity = 'hoenn-hydro-gp-course'
  t.version = '11.5'
  t.window = false
  for _, m in ipairs({'audio', 'event', 'graphics', 'joystick', 'keyboard', 'mouse', 'physics', 'sound', 'system',
    'thread', 'touch', 'video', 'window', 'font'}) do
    t.modules[m] = false
  end
end
