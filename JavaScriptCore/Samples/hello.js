function addBonus(value) {
    return value + 1;
}

const prompt = "Enter your name: ";
print(prompt);
let name = readline();
const scores = [2, 3, 4];
let total = 0;

for (let index = 0; index < 3; index++) {
    total += scores[index];
}

var retries = 0;
while (retries < 1) {
    retries++;
}

let adjusted = addBonus(total);
let isPassing = adjusted >= 10;
if (isPassing) {
    console.log("Hello", name, "your score is", adjusted);
} else {
    print("Hello", name, "your score is", adjusted);
}
console.log("Passing:", isPassing);

switch (total) {
    case 9:
        console.log("All scores added correctly.");
        break;
    default:
        console.log("Unexpected total:", total);
        break;
}
