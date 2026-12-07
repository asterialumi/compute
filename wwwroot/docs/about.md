# About Compute

Hello. Thanks for using Compute!

This website is meant to be a prototype for a much bigger scale. It's similar to the topic of **Multithreading**. If you're unfamiliar with the concept, picture a problem that a computer must solve. In the case that it's only one **thread**, the computer performs instructions from top to bottom with no signs of multitasking. But introduce another thread, and it becomes a little faster, as long as the work is being divided properly into **chunks**. It's a little bit too simplified, but you get the idea. Each of them can divide the work, sometimes in unpredictable steps, but two hands are better than one. Using multiple threads also makes use of the computer's resources (your CPU), and in fact, a lot of internal processes already makes use of a lot of threads. Many underestimate just how powerful our computing power has become, in comparison to the 80s or 90s.

In a nutshell, Compute is a way to get users to *share their CPU resources* to perform a job faster. Anyone can post a job, and anyone can volunteer to donate a tab.

But, the problems here aren't actually that big, like counting primes or finding the longest collatz. It would be arguably faster to compute these problems with a quick program you've wrote in, let's say, C++ or Java, because every chunk processing here has **database overhead**. More chunks means more round trips to the database, and the decision to the number of chunks only becomes more meaningful if it's the kind of problem that would take the user hours, days, or even months, to complete. Problems like that appear in scientific fields like in NASA, or even procedural world generation like in Minecraft (more specifically: finding a seed from an image. you may want to look that up actually). In actual use, problems introduced here would usually take seconds and rarely minutes to solve.

That's the point though. And this website shows that it's possible. This ***is*** the framework.

Take a problem, choose an input range, pick the amount of chunks (work) that the computer must do, and post it. Your tabs act like the **threads** in this case. The more you donate, the more tabs will race on how many chunks they can solve. Each chunk can only be processed by one volunteer at a time, and it cannot be further divided into smaller chunks. With ten chunks and two tabs for instance, it won't always mean it's equally divided because there's always that small variability that a tab might take faster to collect a chunk before the other tab does. This is called a **race condition** (though for this website, that case is being handled).

Try to post two jobs with different amount of chunks, and see which is faster. Try to post two jobs with different amount of tabs being donated as well (such as one versus three, all started at the same time), and compare the elapsed time. The first case illustrates the problem of having too much chunks versus too little tabs, and the second case explains multithreading at work.

These experiments aren't your best bet still, because of the database overhead I explained earlier. But in a real-life scenario, if this is to be implemented with bigger-scale problems, then the importance of multithreading and volunteerism is being highlighted as well. *"A group of small volunteers that makes a big solution"*. That ties a lot to the theme of the website, which is **Fireflies**.

Thank you for listening to my TED Talk lmao. I hope I've atleast shone some light into the topic, and to how this web app could be better used in the future.

> *A bit related, but if you're interested in this topic, you might also be interested in **P versus NP**. Also, another term that gets tossed around which is similar to Multithreading is **Parallel Processing**.*
