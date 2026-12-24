# How Flex works

The Surface controller and the keyboard can report different postures. Flex uses the existing Windows driver to ask the keyboard for typing mode while the tablet stays in book mode.

| Tablet | Keyboard | What Flex does |
| --- | --- | --- |
| 03 | 03 | Confirms laptop mode and resumes monitoring after a pause. |
| 06 | 06 | If allowed, rechecks both devices and requests 03 right away. |
| 06 | 03 | Leaves the keyboard alone. This is the expected result of a correction. |
| 03 | 06 | Waits for the transition to finish. |

## When Flex waits

If a reading reports a detached keyboard (01), a closed cover (02), a canvas fold (04) or a keyboard folded back (05), Flex pauses corrections. It keeps monitoring and forgets any earlier correction. Going straight from 05 to 06 won’t turn the keys back on.

To resume, attach the keyboard and return to laptop mode. Flex checks that the tablet, its lid report and the keyboard all agree on 03. A 03 from the keyboard alone can be the result of Flex’s own request.

You can turn Flex on manually while already in book mode. After sign-in, wake or reconnection, Flex waits for laptop mode first.

## Timing

Flex normally checks about every 100 ms. When Windows reports a change, Flex checks every 10 ms for up to 250 ms. The Windows notification only triggers a read.

On a matching 06, Flex checks the connection and reads the postures again in the same pass. There’s no fixed wait before the first request. The sensors, driver and keyboard still take time to respond.

## What happens if the keyboard switches off again?

Flex reads the keyboard after each request. If the keyboard confirms 03 and then returns to 06, Flex can ask again. Requests are at least 500 ms apart. Flex stops if it would need a fifth activation within eight seconds or if the keyboard fails to confirm the change within 1.8 seconds.

Turning Flex off requests a return to 06 only if Flex attempted a correction and the same keyboard still reports 03 while the tablet reports 06.

**Turn Flex off before folding the keyboard back.** On its side, a Surface can report 06 even with the keyboard folded. Flex cannot reliably tell those positions apart. If the keyboard gets stuck, turn the Surface upright, then detach and reconnect the keyboard if needed.

## Windows integration

The first manual launch adds Flex to Startup apps. You can disable it in Task Manager.

Choose **Yes** when Flex asks about automatic access and approve the Windows prompt once. Flex installs a protected copy in Program Files and a visible task for your account. The task only runs when Flex requests it. Updating Flex can require approval again. To undo setup, right-click the tray icon and choose **Remove automatic access**.
