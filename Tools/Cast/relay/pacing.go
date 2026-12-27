package main

import "time"

// Space large access units only. Absolute deadlines avoid accumulating timer
// error. A queue replacement never blocks ingress or another receiver.
func batchDelay(index, count int) time.Duration {
	if count < 24 || index <= 0 || index%4 != 0 {
		return 0
	}
	return 12 * time.Millisecond * time.Duration(index) / time.Duration(count)
}

func waitBatch(start time.Time, index, count int, done <-chan struct{}) bool {
	delay := batchDelay(index, count)
	if delay <= 0 {
		return true
	}
	left := time.Until(start.Add(delay))
	if left <= 0 {
		return true
	}
	timer := time.NewTimer(left)
	defer timer.Stop()
	select {
	case <-done:
		return false
	case <-timer.C:
		return true
	}
}
