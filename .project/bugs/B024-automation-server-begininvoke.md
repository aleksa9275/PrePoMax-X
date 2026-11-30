# B024 — The automation server served no model call on macOS and Linux (fixed)

Found 30 November 2026 while testing F001 through the automation server (`--rpc On`). `ping` answered, but `status`,
`exec`, `eval` and `history` failed with "Object reference not set to an instance of an object". `RpcUiThread.Run`
puts each call on the window's thread with `Control.BeginInvoke` and waits on the result's `AsyncWaitHandle`; the
port's WinForms model (`X/UI/FormsCompat/Controls.cs`) returned `null` from `BeginInvoke`. Every Windows build has
a real result, so this was a port bug (all macOS and Linux previews, with and without a window).

Fix: `BeginInvoke` returns a result that is signalled when the call has run, holding its value or exception, and
`EndInvoke` exists, as in WinForms. Exceptions still reach the caller (inline) or the message loop (posted), as
before. Verified: `X/Features/ConnectedMeshing/Checks/run_history.py` drives a session over the Unix socket of the
automation server (status, exec, undo, save, open, exit). Not run: upstream's `Test_Rpc_Live_Session.py`, whose
client opens a Windows pipe path.
