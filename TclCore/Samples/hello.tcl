proc sumTo {limit} {
    set total 0
    set i 1
    while {$i <= $limit} {
        set total [expr {$total + $i}]
        set i [expr {$i + 1}]
    }
    return $total
}

puts -nonewline "Enter a limit: "
gets stdin limit
set answer [sumTo $limit]
if {$answer == 15} {
    puts "Sum is 15"
} elseif {$answer == 0} {
    puts "The input was not a positive limit"
} else {
    puts "Sum:"
    puts $answer
}

for {set i 0} {$i < 2} {set i [expr {$i + 1}]} {
    puts [string length $answer]
}
foreach word {Tcl procedural sample} {
    puts $word
}
