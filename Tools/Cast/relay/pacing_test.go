package main

import (
	"testing"
	"time"
)

func TestP13Spacing(t *testing.T) {
	for _, count := range []int{1, 10, 23, 24, 56, 320, 2048} {
		var last time.Duration
		for j := 0; j < count; j++ {
			d := batchDelay(j, count)
			if count < 24 || j == 0 || j%4 != 0 {
				if d != 0 {
					t.Fatal("unexpected delay")
				}
				continue
			}
			if d <= last || d >= 12*time.Millisecond {
				t.Fatal("batch budget")
			}
			last = d
		}
	}
	done := make(chan struct{})
	close(done)
	if waitBatch(time.Now().Add(time.Second), 20, 24, done) {
		t.Fatal("revoked")
	}
	if !waitBatch(time.Now().Add(-time.Second), 20, 24, done) {
		t.Fatal("late deadline")
	}
}
